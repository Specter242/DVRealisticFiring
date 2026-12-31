using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityModManagerNet;
using DV.Items;
using LocoSim.Definitions;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using RealisticFiring.Patches;
using RealisticFiring.Sim;
using RealisticStackEffects;

namespace RealisticFiring.AdapterCheck
{
 internal static class Program
    {
        private const string Id = "firebox";

        private static int failures;

        private static void CheckGaugePressureHints()
        {
            Check(Math.Abs(InjectorRig.HoseMaxGauge - 0.5f) < 0.0001f,
                "the cold-hose pressure hint is 0.5 gauge bar, using the cab's one-bar atmosphere");
            Check(Math.Abs(InjectorRig.PlantGauge - 10.36f) < 0.0001f,
                "the direct-steaming pressure hint is 10.36 gauge bar without changing its absolute limit");
        }

        private static void CheckHoseLandmarks()
        {
            // All nine engines in the player guide/booklet, including both 8F liveries.
            var cases = new[]
            {
                ("LocoS282A", "low on the left side of the smokebox", "low on the left behind the last driving wheel, just ahead of the cab"),
                ("LocoS060", "low on the right side of the smokebox", "on the left ahead of the cab, below the firebox"),
                ("Jk3A", "low on the left side of the smokebox, tilted slightly upward", "on the left ahead of the cab, below the firebox"),
                ("em_lms_8f_loc_grey", (string)null, "low on the left side of the firebox, below the cab"),
                ("em_lms_8f_loc_black", (string)null, "low on the left side of the firebox, below the cab"),
                ("S464-730", "low on the left side of the smokebox", "on the left below the cab, at the rear of the boiler"),
                ("FEF-3", "low on the left side of the smokebox", "on the left outside the firebox, below the cab"),
                ("S484-840A", "low on the left side of the smokebox", "on the left below the cab, at the rear of the boiler"),
                ("A.T.&S.F. 2901-A", "low on the left side of the smokebox", "on the left below the cab, at the rear of the boiler"),
                (Visuals.QjStokerCab.Livery, "low on the left side of the smokebox, tilted upward", "on the left at the plain gray spigot ahead of the cab"),
            };
            // A deliberately contradictory position proves known engines use the
            // landmark instead of the old coordinate-based front/middle guess.
            var at = new UnityEngine.Vector3(1f, 3f, -8f);
            foreach (var row in cases)
            {
                Check(Shed.ShedConnections.Describe(row.Item1, true, at, 10f) == row.Item3,
                    row.Item1 + ": water/direct-steam hint names its documented fitting");
                Check(Shed.ShedConnections.Describe(row.Item1, false, at, 10f) ==
                    (row.Item2 ?? Shed.ShedConnections.Describe(at, 10f)),
                    row.Item1 + ": blower hint names its documented fitting, without inventing an 8F fitting");
            }
            foreach (var id in new[] { "unlisted-engine", "", null })
                foreach (var water in new[] { false, true })
                    Check(Shed.ShedConnections.Describe(id, water, at, 10f) == "high on the right side, toward the rear",
                        "unknown or missing livery retains actual socket coordinates for either hose");
        }

        private static int Main(string[] args)
        {
            // The service stations are found in the loaded world; away from the game, none (a check stands in its own).
            Shed.ShedStands.IsServiceTrack = _ => false;
            if (args.Length == 1 && args[0] == "--qj-backend")
            {
                QjBackendChecks.Run(Check);
                return failures == 0 ? 0 : 1;
            }
            if (args.Length == 2 && args[0] == "--throttle-calibration") return ThrottleBench.Calibration(args[1]);
            if (args.Length == 2 && args[0] == "--qj-calibration") return ThrottleBench.Calibration(args[1], "S2102-870", 17.3f);
            if (args.Length > 0 && (args[0] == "--throttle-bench" || args[0] == "--throttle-sensitivity"))
            {
                if (args.Length < 2 || args.Length > 3 || (args.Length == 3 && args[2] != "--quick"))
                { Console.Error.WriteLine("Usage: --throttle-bench|--throttle-sensitivity OUTPUT_DIRECTORY [--quick]"); return 2; }
                return args[0] == "--throttle-sensitivity" ? ThrottleBench.Sensitivity(args[1], args.Length == 3)
                    : ThrottleBench.Run(args[1], args.Length == 3);
            }
            if (args.Length == 1 && args[0] == "--gauge-pressure")
            {
                CheckGaugePressureHints();
                return failures == 0 ? 0 : 1;
            }
            CheckGaugePressureHints();
            CheckHoseLandmarks();
            var consist = (Trainset)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Trainset));
            var otherConsist = (Trainset)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Trainset));
            Check(Patches.SavedCouplingGuard.ClosesLoop(true, consist, consist)
                && !Patches.SavedCouplingGuard.ClosesLoop(false, consist, consist)
                && !Patches.SavedCouplingGuard.ClosesLoop(true, consist, otherConsist)
                && !Patches.SavedCouplingGuard.ClosesLoop(true, null, null),
                "only a saved connection back into its own trainset is refused");
            Check(Shed.StandPlugWatch.GripBuried(100.08f, 100.05f)
                && !Shed.StandPlugWatch.GripBuried(100.04f, 100.05f)
                && !Shed.StandPlugWatch.GripBuried(100.054f, 100.05f)
                && !Shed.StandPlugWatch.GripBuried(100.08f, float.NegativeInfinity),
                "ballast recovery requires a known grip fully covered beyond contact tolerance");
            var shoulder = new UnityEngine.Vector3(-1f, 0.12f, -1f);
            var next = new UnityEngine.Vector3(-1f, 0.16f, 1f);
            var edge = new UnityEngine.Vector3(3f, 0.04f, -1f);
            Check(Math.Abs(Shed.Ballast.Above(shoulder, next, edge) - 0.12f) < 1e-5f
                && Math.Abs(Shed.Ballast.Above(edge, next, shoulder) - 0.12f) < 1e-5f
                && float.IsNegativeInfinity(Shed.Ballast.Above(shoulder, next, next))
                && float.IsNegativeInfinity(Shed.Ballast.Above(shoulder, next, new UnityEngine.Vector3(-2f, 1f, 0f))),
                "a colliderless bed follows grade and shoulder slope and ends at the actual mesh edge");
            RealisticFiring.Main.Settings = new Settings { LogCoalDeliveries = false };
            var gameParams = new SimGameParams(false, false, false, 1f, 1f);
            var def = new FireboxDefinition { ID = Id };

            var stock = new Firebox(def);
            var mine = Create(def, gameParams);
            Check(Describe(stock) == Describe(mine),
                $"same ports, types, defaults, and port references ({stock.GetAllPorts().Count} ports, {stock.GetAllPortReferences().Count} references)");
            Check(stock.id == mine.id && mine.HasSaveData, "same component ID, with save data");

            // Add-and-reset delivery, as FireboxSimController.TransferCoal and CCL's stoker write it.
            foreach (var c in new SimComponent[] { stock, mine })
            {
                P(c, "COAL_CONTROL_EXT_IN").Value += 7.5f;
                P(c, "COAL_CONTROL_EXT_IN").Value += 100f;
            }
            Check(P(mine, "COAL_CONTROL_EXT_IN").Value == 0f, "delivery port resets to 0");
            Check(P(mine, "COAL_LEVEL").Value == P(stock, "COAL_LEVEL").Value,
                $"overfilled coal level matches stock ({P(mine, "COAL_LEVEL").Value} kg)");
            Check(mine.LastDeliveryMass > 0f && mine.LastDeliveryMass < 100f,
                $"the last delivery shows what landed, not what was sent ({mine.LastDeliveryMass:F1} of 100 kg)");
            foreach (var c in new SimComponent[] { stock, mine })
                P(c, "COAL_CONTROL_EXT_IN").Value += -20f;
            Check(Math.Abs(P(mine, "COAL_LEVEL").Value - P(stock, "COAL_LEVEL").Value) < 1e-3f, "negative delivery removes coal like stock");

            // A steady draft, as SteamExhaust would provide.
            var air = new Port("exhaust", new PortDefinition(PortType.READONLY_OUT, PortValueType.MASS_RATE, "AIR_FLOW"), 4f);
            mine.GetAllPortReferences().Single(r => r.id == $"{Id}.AIR_FLOW").SetPortReference(air);

            P(mine, "IGNITION_EXT_IN").ExternalValueUpdate(1f);
            mine.Tick(0.02f);
            Check(P(mine, "FIRE_ON").Value == 0f && P(mine, "IGNITION_EXT_IN").Value == 0f, "stock ignition request cannot bypass wood and rag lighting and resets");
            CheckLighterLightsCoal(def, gameParams, air);
            mine.Model.Restore(true, mine.Model.CoalMass);
            for (var i = 0; i < 500; i++)
                mine.Tick(0.02f);
            Check(P(mine, "COAL_ENV_DAMAGE_METER").Value > 0f, $"environmental damage meter accumulates ({P(mine, "COAL_ENV_DAMAGE_METER").Value:F2} kg)");
            Check(P(mine, "TEMPERATURE").Value > 100f && P(mine, "HEAT").Value > 0f, "fire heats");

            // The fire-dump lever (COAL_DUMP_CONTROL, 0.5 at center) doubles as the rocking grate lever.
            var lever = new Port("coalDump", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 0.5f);
            var grate = Create(def, gameParams);
            grate.GetAllPortReferences().Single(r => r.id == $"{Id}.COAL_DUMP_CONTROL").SetPortReference(lever);
            grate.GetAllPortReferences().Single(r => r.id == $"{Id}.AIR_FLOW").SetPortReference(air);
            grate.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 60f });
            Run(grate, 60f);
            var ashBeforeRock = grate.Model.AshMass;
            var dumpedBeforeRock = grate.Model.CoalDumped;
            lever.Value = 0f;
            Run(grate, 0.3f);
            lever.Value = 0.5f;
            Run(grate, 0.3f);
            Check(grate.Model.AshMass < 0.6f * ashBeforeRock && grate.Model.CoalDumped == dumpedBeforeRock,
                $"a quick rock of the dump lever shakes the grate (ash {ashBeforeRock:F2} -> {grate.Model.AshMass:F2} kg) without dumping");
            P(grate, "COAL_CONTROL_EXT_IN").Value += 60f;
            var dumpedBeforeHold = grate.Model.CoalDumped;
            lever.Value = 0f;
            Run(grate, 3f);
            lever.Value = 0.5f;
            Check(grate.Model.CoalDumped - dumpedBeforeHold > 5f,
                $"holding the dump lever over dumps the fire ({grate.Model.CoalDumped - dumpedBeforeHold:F1} kg dumped)");

            // A lever value stuck over the dump point (a multiplayer desync) drops one hold's share, not the fire.
            Run(grate, 2f);
            var coalBeforeStuck = grate.Model.CoalMass;
            lever.Value = 1f;
            Run(grate, 60f);
            var coalAfterStuck = grate.Model.CoalMass;
            Check(coalAfterStuck > 0.6f * coalBeforeStuck && P(grate, "COAL_DUMP_FLOW_NORMALIZED").Value == 0f,
                $"a dump lever stuck over for a minute takes one hold's share ({coalBeforeStuck:F1} -> {coalAfterStuck:F1} kg) and stops");
            lever.Value = 0.5f;
            Run(grate, 1f);
            lever.Value = 1f;
            Run(grate, 4f);
            lever.Value = 0.5f;
            Check(grate.Model.CoalMass < coalAfterStuck - 5f,
                $"back through center, the next hold dumps again ({coalAfterStuck:F1} -> {grate.Model.CoalMass:F1} kg)");

            var save = mine.GetSaveStateData();
            Check(save.Value<bool>("fireOn") && save["coalMass"] != null && save["coalEnvDmg"] != null && save["rfZones"] is JArray
                  && save["rfFireman"] == null && save["rfStarters"] is JArray,
                "save has the stock keys plus rfZones (and no fireman's mode while he is off)");
            var stockReader = new Firebox(def);
            stockReader.SetGameParams(gameParams);
            stockReader.SetSaveStateData(save);
            stockReader.Tick(0.02f);
            Check(Math.Abs(P(stockReader, "COAL_LEVEL").Value - save.Value<float>("coalMass")) < 0.05f && P(stockReader, "FIRE_ON").Value == 1f,
                "the stock firebox loads the mod's save");

            var copy = Create(def, gameParams);
            copy.SetSaveStateData(save);
            Check(P(copy, "COAL_LEVEL").Value == P(mine, "COAL_LEVEL").Value && P(copy, "FIRE_ON").Value == 1f
                  && save["rfZones"].ToString() == copy.GetSaveStateData()["rfZones"].ToString(),
                "the mod loads its own save, zones included");

            var fromStock = Create(def, gameParams);
            fromStock.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 36f, ["coalEnvDmg"] = 12f });
            Check(P(fromStock, "COAL_LEVEL").Value == 36f && P(fromStock, "FIRE_ON").Value == 1f
                  && P(fromStock, "COAL_ENV_DAMAGE_METER").Value == 12f, "the mod loads a stock save");

            // Door air through the port FireboxSimController names.
            var closedDoorAir = mine.Model.DoorAirFlow;
            var door = new Port("door", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            mine.AttachDoorPort(door);
            door.Value = 1f;
            mine.Tick(0.02f);
            Check(mine.DoorOpening == 1f && mine.Model.DoorAirFlow > 5f * closedDoorAir,
                $"door port feeds air above the fire ({closedDoorAir:F2} -> {mine.Model.DoorAirFlow:F2} kg/s)");

            P(mine, "EXTINGUISH_EXT_IN").ExternalValueUpdate(1f);
            mine.Tick(0.02f);
            Check(P(mine, "FIRE_ON").Value == 0f && P(mine, "EXTINGUISH_EXT_IN").Value == 0f, "extinguish request puts the fire out and resets");

            // Boiler-broken shutdown fires on the referenced port's change.
            var broken = new Port("boiler", new PortDefinition(PortType.READONLY_OUT, PortValueType.STATE, "IS_BROKEN"));
            var lit = Create(def, gameParams);
            lit.GetAllPortReferences().Single(r => r.id == $"{Id}.BOILER_BROKEN_STATE").SetPortReference(broken);
            lit.InitializationAfterConnecting();
            lit.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 20f });
            broken.Value = 1f;
            Check(P(lit, "FIRE_ON").Value == 0f && !lit.Model.FireOn, "a broken boiler puts the fire out");

            // The loco start-up (StartupHelper.Startup) fills the firebox with
            // TransferCoal(9999999) and lights it; StartupPatch then lays the
            // ready fire.
            var started = Create(def, gameParams);
            started.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 10f });
            P(started, "COAL_CONTROL_EXT_IN").Value += 9999999f / 4f;
            P(started, "IGNITION_EXT_IN").ExternalValueUpdate(1f);
            started.PrepareFire();
            started.Tick(0.02f);
            Check(started.Model.FireOn && P(started, "FIRE_ON").Value == 1f
                  && started.Model.Zones.All(z => z.Fresh == 0f && z.Burning > 0f)
                  && Math.Abs(P(started, "COAL_LEVEL").Value - 0.5f * started.Model.Parameters.MaxCoalCapacity) < 0.5f
                  && started.LastDeliveryMass == 0f,
                $"start-up lays a medium, burning fire ({P(started, "COAL_LEVEL").Value:F1} kg of {started.Model.Parameters.MaxCoalCapacity:F0}), not a box of green coal");

            // A stoker's per-tick trickle is continuous feed, not a shovelful.
            var stoked = Create(def, gameParams);
            stoked.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 20f });
            for (var i = 0; i < 10; i++)
                P(stoked, "COAL_CONTROL_EXT_IN").Value += 0.2f;
            Check(stoked.LastDeliveryMass == 0f && Math.Abs(stoked.TakeContinuousFeed() - 2f) < 1e-3f
                  && Math.Abs(P(stoked, "COAL_LEVEL").Value - 22f) < 1e-3f,
                "a stoker's trickle feeds the fire as continuous feed, not as shovelfuls");

            CheckInjector(gameParams);
            GwiInjectorChecks.Run(gameParams, Check);
            CheckVrLeverHold();
            CheckInjectorSteamValve(gameParams);
            CheckInjectorSteamValve(gameParams, "LocoS282A");
            CheckInjectorNeutralState();
            CheckJk3Injectors(gameParams);
            CheckLms8FInjectors(gameParams);
            Lms4FChecks.Run(gameParams, Check);
            BoringNarrowGaugeChecks.Run(gameParams, Check);
            CheckJk3Firebox(gameParams);
            CheckBoilerWater();
            GaugeGlassChokeChecks.Run(gameParams, Check);
            RearrangedS282Checks.Run(gameParams, Check);
            CheckServiceGrace();
            CheckSniftingValves();
            CheckAutoFireDoor();
            PerLocoUpgradesChecks.Run(Check);
            VrParityChecks.Run(gameParams, def, Check);
            CheckGlassTilt();
            CheckFiremanGlassDisplay();
            CheckOverlayBoilerFallback();
            CheckVrShedHoseParts();
            CheckStoker(gameParams, def);
            QjCabChecks.Run(Check);
            ChuffChecks.Run(Check);
            CabPreloadChecks.Run(Check);
            CabRayChecks.Run(Check);
            S282PaintChecks.Run(Check);
            EngineWrapperChecks.Run(Check);
            ChuffSynthEngineChecks.Run(Check);
            CheckRearrangedBoost();
            QjBackendChecks.Run(Check);
            PlumeTimingChecks.Run(Check);
            CheckWorkers();
            InjectorAudioChecks.Run(Check);
            CheckOilBurner(gameParams);
            TenderSandChecks.Run(Check);
            S282OilTenderChecks.Run(Check);
            S282CabFittingsChecks.Run(Check);
            LiveConversionChecks.Run(Check);
            StartingSupplyChecks.Run(Check);
            ThrowAimChecks.Run(Check);
            CheckClientMirror(gameParams, def);
            CheckBooster();
            CheckCylinders(gameParams);
            CheckDriftDrag(gameParams);
            CheckSteamPath(gameParams);
            CheckBlower(gameParams);
            CheckAirPump(gameParams);
            CheckSafetyValveFit(gameParams);
            CheckCoalStore(gameParams);

            CheckControlSteps();
            CheckShovelLoads();
            CheckFiremanHand();
            CheckPatchTargets();
            CheckStackEffectsFeed();
            CheckPlumeReinitialization();
            CheckPatchEachClass();
            ContainmentChecks.Run(Check);
            CheckCarPoolGuard();
            CheckHudStaleGaugeGuard();
            var after = false;
            var contained = true;
            try
            {
                Patches.SetupGuard.Run(null, "check", () => throw new InvalidOperationException("a fitting that breaks"));
                after = true;
            }
            catch (Exception)
            {
                contained = false;
            }
            Check(contained && after, "a car's setup step that throws is logged and the setup goes on (SetupGuard)");
            CheckPurchaseGuard();
            Check(AccessTools.Field(typeof(ShovelNonPhysicalCoal), "_coalMassLoaded")?.FieldType == typeof(float),
                "the shovel's load is readable, for saying a shovelful does not fit the firebox");
            CheckFireIronLoading();
            CheckFiringTablet();
            CheckFiringManual();
            CheckFiringTabletVrButtonSpec();
            CheckFiremanOrders();
            CheckFiringTabletStartingItems();
            CommsTabletChecks.Run(Check);
            FlameGlyphChecks.Run(Check);
            TabletSettingsChecks.Run(Check);
            ProfileRegistryChecks.Run(Check);
            FittingsChecks.Run(Check);
            FiremanApiChecks.Run(Check);
            ApiChecks.Run(Check);
            MakerFitChecks.Run(Check);
            CabooseStoveChecks.Run(Check);
            ChecklistChecks.Run(Check);
            FiringReportChecks.Run(Check);
            FuelParChecks.Run(Check);
            BoilerAndSuperheaterCareChecks.Run(Check);
            GuestReadoutChecks.Run(gameParams, Check);
            GuestOilChecks.Run(gameParams, Check);
            StandingEngineChecks.Run(Check);
            GuestFiremanChecks.Run(gameParams, Check);
            GuestFiremanChecks.RoadFollowed(gameParams, Check);
#if DVMP
            DvMpChecks.Run(Check);
#endif
            CheckNewDefaults();
            CheckKeypadLayout();
            CheckKeypadDelivery();
            CheckOilIgnitionBinding();
            CheckFireboxQualitySettings();
            CheckInjectorModelPrototype();
            CheckAshpanDisposal();
            CheckSmokeFees();
            CheckOwnedEngineFees();
            CheckShedStandReload();
            CheckShedSitesWaitForWorld();
            CheckRetiredBrakeSetting();
            Check(AccessTools.Field(typeof(DV.Interaction.AGrabHandler), Visuals.FiringValvePassThrough.PassThroughField)?.FieldType
                  == typeof(DV.Interaction.AGrabHandler.InteractionPassThroughDelegate),
                "a control's pass-through is wrappable, so the oil burner's valves can be reached past the firing valve");
            ImperialChecks.CheckHudReadings(Check);
            ImperialChecks.CheckDialTextureUpload(Check);
            ImperialChecks.CheckSteamPressureGaugeFix(Check);
            // Optional installed mods, by file name: Multiplayer's and Skin Manager's assemblies.
            foreach (var path in args.Where(File.Exists))
            {
                if (Path.GetFileName(path) == "Multiplayer.dll")
                    CheckMultiplayerCabHooks(path);
                else if (Path.GetFileName(path) == Items.SkinManagerFireIronLoading.AssemblyName + ".dll")
                    CheckSkinManagerFireIron(path);
                else if (Path.GetFileName(path) == SeasonsMod.AssemblyName + ".dll")
                    CheckDvSeasons(path);
                else if (Path.GetFileName(path) == ImperialLink.AssemblyName + ".dll")
                    ImperialChecks.Run(path, Check);
                else if (Path.GetFileName(path) == CommsTabletLink.HostAssembly + ".dll")
                    CommsTabletChecks.CheckWithHost(path, Check);
                else if (Path.GetFileName(path) == "CareerManagerAPI.dll")
                    CheckCareerManagerApi(path);
            }
            Console.WriteLine(failures == 0 ? "All adapter checks passed" : $"{failures} adapter checks failed");
            return failures == 0 ? 0 : 1;
        }

        private static void CheckCareerManagerApi(string path)
        {
            Check(!Upgrades.UpgradesCareerManagerApi.Hook(), "No Career Manager API leaves the stock kiosk path available");
            var resolve = ModResolver(path);
            AppDomain.CurrentDomain.AssemblyResolve += resolve;
            var entry = new UnityModManager.ModEntry(new UnityModManager.ModInfo { Id = "CareerManagerAPI", Version = "0.1.4" }, "");
            try
            {
                var api = Assembly.LoadFrom(path).GetType("CareerManagerAPI.CareerManagerAPI", true);
                // Simulate UMM activation without launching Unity or creating a kiosk.
                AccessTools.Field(typeof(UnityModManager.ModEntry), "mActive").SetValue(entry, true);
                UnityModManager.modEntries.Add(entry);
                Check(Upgrades.UpgradesCareerManagerApi.Hook(), "Upgrades subscribes before any kiosk Awake");
                Check(Upgrades.UpgradesCareerManagerApi.Hook(), "Kiosk retry keeps Career Manager API active");
                var handlers = (Delegate)AccessTools.Field(api, "CareerManagerAwake").GetValue(null);
                Check(handlers?.GetInvocationList().Count(h => h.Method.DeclaringType == typeof(Upgrades.UpgradesCareerManagerApi)) == 1,
                    "Startup and kiosk retry register Upgrades exactly once");
            }
            finally
            {
                UnityModManager.modEntries.Remove(entry);
                AppDomain.CurrentDomain.AssemblyResolve -= resolve;
            }
        }

        private static void Run(SimComponent component, float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.02f)
                component.Tick(0.02f);
        }

        private static void CheckSmokeFees()
        {
            DV.Logic.Job.TrackID Track(string id)
            {
                var parts = id.Split('-');
                return new DV.Logic.Job.TrackID(parts[0], parts[1], parts[2], parts[3]);
            }
            var towns = new[] { "HB-F-01-LP", "CW-B-03-LP", "CS-A-01-LP", "MF-D-02-LP", "FF-B-01-LP" };
            Check(towns.All(id => SmokeFees.DistrictFor(Track(id)) != SmokeDistrict.None),
                "smoke fees recognize only the five explicitly named town passenger districts");
            var free = new[] { "CS-A-03-L", "HB-A-01-L", "CW-A-01-M", "MF-A-01-I", "FF-A-01-S", "GF-C-02-LP", "SM-A-01-M", "OR-A-01-S", "#Y-#S-01-M" };
            Check(free.All(id => SmokeFees.DistrictFor(Track(id)) == SmokeDistrict.None)
                && SmokeFees.DistrictFor(null) == SmokeDistrict.None,
                "industrial-only sections, rural stations, main lines and missing tracks have no smoke fee");

            var storage = Track("HB-F-03-SP");
            var platform = Track("HB-F-01-LP");
            var allowance = new SmokeFees();
            Check(SmokeFees.IsLightUpTrack(storage) && !SmokeFees.IsLightUpTrack(platform)
                && SmokeFees.IsLightUpTrack(Track("CS-M-01-S")) && !SmokeFees.IsLightUpTrack(null),
                "cold light-up is exempt on town passenger storage and existing service tracks, but not platforms or missing tracks");
            Check(allowance.LightUpAllowed(storage) && allowance.LightUpAllowed(storage)
                && !allowance.LightUpAllowed(platform) && !allowance.LightUpAllowed(null),
                "the cached light-up exemption follows rear-track changes without leaking onto a platform");

            var coal = Create(new FireboxDefinition { ID = Id }, new SimGameParams(false, false, false, 1f, 1f));
            var oil = new RealisticOilFirebox(new FireboxDefinition { ID = Id }, null);
            var meter = P(coal, "COAL_ENV_DAMAGE_METER");
            meter.Value = 12f;
            var account = coal.SmokeFees;
            var flow = account.Assess(240, meter, SmokeDistrict.CitySouth, 1, true, false, 2f);
            Check(meter.Value == 62f && account.Model.State.Charged == 100,
                "a 100-dollar smoke surcharge adds 50 resource units at a 2-dollar stock tariff without replacing existing debt");
            var saved = coal.GetSaveStateData();
            var restored = Create(new FireboxDefinition { ID = Id }, new SimGameParams(false, false, false, 1f, 1f));
            restored.SetSaveStateData(saved);
            Check(restored.SmokeFees.Model.State.Equals(account.Model.State) && P(restored, "COAL_ENV_DAMAGE_METER").Value == 62,
                "coal save/load retains the smoke grace, warning, district, visit cap and stock environmental debt exactly once");
            oil.SetSaveStateData(saved);
            var oilAgain = new RealisticOilFirebox(new FireboxDefinition { ID = Id }, null);
            oilAgain.SetSaveStateData(oil.GetSaveStateData());
            Check(oilAgain.SmokeFees.Model.State.Equals(account.Model.State)
                && P(oilAgain, "COAL_ENV_DAMAGE_METER").Value == 62,
                "oil fireboxes retain the same smoke allowance and environmental debt through their own save path");
            var oldSave = new JObject { ["coalEnvDmg"] = 5f };
            restored.SetSaveStateData(oldSave);
            Check(restored.SmokeFees.Model.State.District == SmokeDistrict.None && P(restored, "COAL_ENV_DAMAGE_METER").Value == 5,
                "loading an older save clears any previous world's allowance without adding or losing its debt");
            restored.SetSaveStateData(new JObject { [SmokeFees.SaveKey] = new JObject { ["Charged"] = "bad", ["District"] = 1 } });
            Check(restored.SmokeFees.Model.State.District == SmokeDistrict.None,
                "malformed smoke allowance data cannot break a firebox save load or manufacture debt");

            var damager = (DV.Simulation.Controllers.EnvironmentDamager)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(DV.Simulation.Controllers.EnvironmentDamager));
            AccessTools.Field(damager.GetType(), "damagerPort").SetValue(damager, meter);
            damager.ResetDamage();
            account.Assess(1000, meter, SmokeDistrict.CitySouth, 1, true, false, 2f);
            Check(damager.Damage == 200f && account.Model.State.Charged == SmokeNuisance.VisitCap,
                "paying the stock debt clears assessed smoke fees but does not reset the 500-dollar visit cap");
            foreach (var price in new[] { 0f, -1f, float.NaN, float.PositiveInfinity }) SmokeFees.Apply(null, meter, 100, price);
            Check(meter.Value == 200f, "missing or invalid tariffs cannot add smoke debt");
            var unavailable = new SmokeFees();
            foreach (var price in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                var noBill = unavailable.Assess(300, meter, SmokeDistrict.CitySouth, 1, true, false, price);
                Check(!noBill.Warning && noBill.Fee == 0 && unavailable.Model.State.District == SmokeDistrict.None,
                    "an unavailable tariff does not record an unbilled charge or consume a warning (" + price + ")");
            }
            var lostPrecision = new SmokeFees();
            var held = meter.Value;
            meter.Value = float.MaxValue;
            var refused = lostPrecision.Assess(240, meter, SmokeDistrict.CitySouth, 1, true, false, 2f);
            Check(refused.Fee == 0 && !refused.Warning && lostPrecision.Model.State.District == SmokeDistrict.None,
                "a meter unable to represent a charge does not consume the visit cap or emit an unbilled notice");
            meter.Value = held;
            var coldStore = new SmokeFees();
            var lightUp = coldStore.Assess(3600, meter, SmokeDistrict.HarborTown, 1, true,
                coldStore.LightUpAllowed(storage), 2f);
            var warmStore = coldStore.Assess(240, meter, SmokeDistrict.HarborTown, 1, true, false, 2f);
            Check(lightUp.Fee == 0 && !lightUp.Warning && warmStore.Fee == 100,
                "passenger storage light-up exemption ends when the engine is warm; it is not a permanent smoke-free siding");
            meter.Value = held;

            var counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.Static);
            if (counter != null)
            {
                var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
                var warm = new SmokeFees();
                for (var i = 0; i < 1000; i++)
                {
                    warm.LightUpAllowed(storage);
                    warm.Assess(.02f, meter, SmokeDistrict.HarborTown, 1, true, false, 2f);
                }
                var beforeBytes = allocated();
                for (var i = 0; i < 10000; i++)
                {
                    warm.LightUpAllowed(storage);
                    warm.Assess(.02f, meter, SmokeDistrict.HarborTown, 1, true, false, 2f);
                }
                var bytes = allocated() - beforeBytes;
                Check(bytes == 0, "cached light-up location and the smoke billing hot path allocate " + bytes + " bytes under Mono");
            }
            meter.Value = held;
            var client = Net.ClientCheck;
            try
            {
                Net.ClientCheck = () => true;
                SmokeFees.Apply(null, meter, 100, 2);
                var state = account.Model.State;
                account.Tick(1000, meter, null, 1, true, false);
                Check(meter.Value == 200f && state.Equals(account.Model.State),
                    "multiplayer clients cannot assess duplicate smoke fees or advance the host's allowance");
            }
            finally { Net.ClientCheck = client; }
            account.Model.Step(600, SmokeDistrict.None, 1, true, false);
            var fresh = account.Model.Step(60, SmokeDistrict.CitySouth, 1, true, false);
            Check(fresh.Warning && fresh.Fee == 0,
                "ten minutes away starts a new visit with the full warning and three-minute grace");
        }

        private static void CheckAshpanDisposal()
        {
            var fire = Create(new FireboxDefinition { ID = Id }, new SimGameParams(false, false, false, 1f, 1f));
            fire.SetSaveStateData(new JObject { ["rfAshpan"] = 50f, ["coalEnvDmg"] = 12f });
            var hopper = new Port("rfAshpan", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 1f);
            fire.AttachAshpanPort(hopper);
            fire.Tick(.1f);
            var dumped = 50f - fire.Model.Ashpan;
            Check(dumped > 0f && Math.Abs(P(fire, "COAL_ENV_DAMAGE_METER").Value - (12f + dumped)) < .0001f,
                "ash dumped outside a service track adds its actual mass to the stock environmental fee meter");

            RealisticFirebox Pan()
            {
                var pan = Create(new FireboxDefinition { ID = Id }, new SimGameParams(false, false, false, 1f, 1f));
                pan.SetSaveStateData(new JObject { ["rfAshpan"] = 50f, ["coalEnvDmg"] = 12f });
                return pan;
            }
            var safe = Pan();
            safe.EmptyAshpan(1f, .1f, atServiceTrack: true);
            Check(safe.Model.Ashpan == fire.Model.Ashpan && P(safe, "COAL_ENV_DAMAGE_METER").Value == 12f,
                "a service track empties the same ash without adding a disposal fee or clearing existing debt");
            safe.EmptyAshpan(0f, 10f, atServiceTrack: false);
            Check(P(safe, "COAL_ENV_DAMAGE_METER").Value == 12f,
                "a closed hopper adds no disposal fee");
            var beforeLeaving = safe.Model.Ashpan;
            safe.EmptyAshpan(1f, 100f, atServiceTrack: false);
            var allPaid = P(safe, "COAL_ENV_DAMAGE_METER").Value;
            safe.EmptyAshpan(1f, 100f, atServiceTrack: false);
            Check(safe.Model.Ashpan == 0f && Math.Abs(allPaid - (12f + beforeLeaving)) < .0001f
                && P(safe, "COAL_ENV_DAMAGE_METER").Value == allPaid,
                "leaving a service track charges only the remaining ash, and an empty pan cannot be charged again");

            var restored = Pan();
            restored.SetSaveStateData(fire.GetSaveStateData());
            Check(restored.Model.Ashpan == fire.Model.Ashpan
                && P(restored, "COAL_ENV_DAMAGE_METER").Value == P(fire, "COAL_ENV_DAMAGE_METER").Value,
                "undumped ash and disposal debt round-trip through the existing rfAshpan and coalEnvDmg save keys");
            var damager = (DV.Simulation.Controllers.EnvironmentDamager)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(DV.Simulation.Controllers.EnvironmentDamager));
            AccessTools.Field(damager.GetType(), "damagerPort").SetValue(damager, P(restored, "COAL_ENV_DAMAGE_METER"));
            Check(damager.Damage == P(fire, "COAL_ENV_DAMAGE_METER").Value,
                "the stock environmental debt reader sees the ash disposal fee");
            damager.ResetDamage();
            var beforeReset = restored.Model.Ashpan;
            restored.EmptyAshpan(1f, .1f, atServiceTrack: false);
            Check(Math.Abs(damager.Damage - (beforeReset - restored.Model.Ashpan)) < .0001f,
                "paying the stock debt clears old disposal charges and subsequent ash starts a new charge");

            var clientCheck = Net.ClientCheck;
            try
            {
                Net.ClientCheck = () => true;
                var client = Pan();
                client.EmptyAshpan(1f, .1f, atServiceTrack: false);
                Check(client.Model.Ashpan == 50f && P(client, "COAL_ENV_DAMAGE_METER").Value == 12f,
                    "a multiplayer client cannot drain ash or duplicate the host's environmental fee");
            }
            finally { Net.ClientCheck = clientCheck; }

            DV.Logic.Job.TrackID Track(string id)
            {
                var parts = id.Split('-');
                return new DV.Logic.Job.TrackID(parts[0], parts[1], parts[2], parts[3]);
            }
            var service = new[] { "SM-A-02-P", "CW-A-02-D", "OR-A-04-S", "OWN-A-02-D", "GF-A-01-D", "FF-A-04-D",
                "HB-T1-01-S", "MF-T1-01-S", "CS-M-01-S", "OWC-T1-01-S", "IMW-T1-01-S", "SM-T1-01-S", "SW-T1-01-S" };
            var isServiceTrack = Shed.ShedStands.IsServiceTrack;
            Shed.ShedStands.IsServiceTrack = id => id == "IMW-A-03-L" || id == "#Y-#S-129-#T";
            try
            {
                Check(service.All(id => Shed.ShedStands.IsAshDisposalTrack(Track(id))),
                    "parking/service tracks and every configured shop and roundhouse accept ash, even before hoses spawn");
                Check(Shed.ShedStands.IsAshDisposalTrack(Track("IMW-A-03-L")) && !Shed.ShedStands.IsAshDisposalTrack(Track("IMW-A-04-L")),
                    "a track through a service station accepts ash, whatever its kind, and its neighbour does not (tracker #171)");
                Check(Shed.ShedStands.IsAshDisposalTrack(Track("#Y-#S-129-#T")) && !Shed.ShedStands.IsAshDisposalTrack(Track("#Y-#S-510-#T")),
                    "an unnamed track through a service station accepts ash (Iron Mine West's, job 4087), and the unnamed one beside it does not");
                // Iron Mine West's stands (job 4087): 0.4 to 1.1 m from their track, the next one 6 m off.
                var a = new UnityEngine.Vector3(0f, 133f, -1f);
                var b = new UnityEngine.Vector3(0f, 133.1f, 1f);
                Check(Shed.ShedStands.UnderStand(a, b, new UnityEngine.Vector3(1.1f, 133.4f, 0.3f))
                    && Shed.ShedStands.UnderStand(a, b, new UnityEngine.Vector3(0.4f, 134f, 1.8f))
                    && !Shed.ShedStands.UnderStand(a, b, new UnityEngine.Vector3(6f, 133.4f, 0f))
                    && !Shed.ShedStands.UnderStand(a, b, new UnityEngine.Vector3(0f, 133.4f, 4f))
                    && !Shed.ShedStands.UnderStand(a, b, new UnityEngine.Vector3(0.5f, 140f, 0f))
                    && Shed.ShedStands.UnderStand(a, a, new UnityEngine.Vector3(1f, 133f, -1f)),
                    "a stand is on a stretch of line within 2 m across the ground and 3 m up or down, not on one 6 m off, past its end or under a bridge");
                var outside = new[] { "SM-A-01-M", "OR-A-03-S", "HB-A-01-L", "MF-A-01-I", "CS-A-01-O", "CS-A-01-SP", "CS-A-01-LP", "HB-T2-01-S" };
                Check(outside.All(id => !Shed.ShedStands.IsAshDisposalTrack(Track(id)))
                    && !Shed.ShedStands.IsAshDisposalTrack(null)
                    && !Shed.ShedStands.IsAshDisposalTrack(Track("#Y-#S-01-P")),
                    "main lines, adjacent sidings, passenger tracks, unknown tracks and other turntable leads are not disposal sites");
                var logic = (DV.Logic.Job.Car)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.Logic.Job.Car));
                var rear = AccessTools.PropertySetter(logic.GetType(), "RearBogieTrack");
                var front = AccessTools.PropertySetter(logic.GetType(), "FrontBogieTrack");
                front.Invoke(logic, new object[] { new DV.Logic.Job.Track(50, Track("SM-A-02-P")) });
                rear.Invoke(logic, new object[] { new DV.Logic.Job.Track(50, Track("SM-A-01-M")) });
                var panOutside = !Shed.ShedStands.CanDisposeAsh(logic);
                rear.Invoke(logic, new object[] { new DV.Logic.Job.Track(50, Track("SM-A-02-P")) });
                var panInside = Shed.ShedStands.CanDisposeAsh(logic);
                rear.Invoke(logic, new object[] { null });
                Check(panOutside && panInside && !Shed.ShedStands.CanDisposeAsh(logic),
                    "the pan's rear track controls the exemption, including crossings into a shed and missing track data");
            }
            finally { Shed.ShedStands.IsServiceTrack = isServiceTrack; }
        }

        private static void CheckOwnedEngineFees()
        {
            var routeOverride = OwnedEngineFees.RouteOverride;
            var priceOverride = OwnedEngineFees.UnitPriceOverride;
            var noticeOverride = OwnedEngineFees.NoticeOverride;
            var registerOverride = OwnedEngineDebt.RegisterOverride;
            var career = Upgrades.Fittings.InCareerOverride;
            var client = Net.ClientCheck;
            try
            {
                var told = new List<string>();
                var listed = new List<OwnedEngineDebt>();
                OwnedEngineFees.NoticeOverride = told.Add;
                OwnedEngineDebt.RegisterOverride = listed.Add;
                OwnedEngineFees.UnitPriceOverride = 3.6f;
                RealisticFirebox Pan()
                {
                    var pan = Create(new FireboxDefinition { ID = Id }, new SimGameParams(false, false, false, 1f, 1f));
                    pan.SetSaveStateData(new JObject { ["rfAshpan"] = 50f, ["coalEnvDmg"] = 12f });
                    return pan;
                }

                // An ordinary engine: the stock meter, as before, and nothing at the career manager.
                OwnedEngineFees.RouteOverride = _ => PenaltyRoute.StockMeter;
                var ordinary = Pan();
                ordinary.EmptyAshpan(1f, .1f, atServiceTrack: false);
                var ordinaryDumped = 50f - ordinary.Model.Ashpan;
                for (var i = 0; i < 300; i++) ordinary.Fees.Tick(.02f);
                Check(ordinaryDumped > 0f && Math.Abs(P(ordinary, "COAL_ENV_DAMAGE_METER").Value - (12f + ordinaryDumped)) < .0001f
                      && told.Count == 0 && listed.Count == 0 && ordinary.Fees.Debt.Units == 0f && !ordinary.Fees.Bill.HasPending,
                    "an ordinary engine's ash dump goes on its stock environmental meter, with no fee of its own at the career manager");

                // An owned engine in a career: a fee of its own at the career manager, told once after the hopper is shut.
                OwnedEngineFees.RouteOverride = _ => PenaltyRoute.Kiosk;
                var owned = Pan();
                for (var i = 0; i < 10; i++)
                {
                    owned.EmptyAshpan(1f, .02f, atServiceTrack: false);
                    owned.Fees.Tick(.02f);
                }
                var ownedDumped = 50f - owned.Model.Ashpan;
                var owedWhileOpen = owned.Fees.Debt.Units;
                var listedWhileOpen = listed.Count;
                var beforeQuiet = told.Count;
                for (var t = 0f; t < 1.5f; t += .02f) owned.Fees.Tick(.02f);
                var afterQuiet = told.Count;
                for (var t = 0f; t < 5f; t += .02f) owned.Fees.Tick(.02f);
                var expected = Math.Floor(ownedDumped * 3.6 * 100.0 + 1e-3) / 100.0;
                Check(ownedDumped > 0f && P(owned, "COAL_ENV_DAMAGE_METER").Value == 12f
                      && Math.Abs(owedWhileOpen - ownedDumped) < .0001f && listedWhileOpen == 1 && listed[0] == owned.Fees.Debt
                      && owned.Fees.Debt.GetDebtType() == DV.ServicePenalty.DebtType.ExistingOther && owned.Fees.Debt.IsPayable && owned.Fees.Debt.IsTaxable
                      && beforeQuiet == 0 && afterQuiet == 0 && told.Count == 1
                      && told[0] == PenaltyBill.Notice(PenaltyFee.AshDump, expected) && told[0].Contains("career manager") && !told[0].Contains("wallet")
                      && !owned.Fees.Bill.HasPending,
                    $"an owned engine's ash dump is owed at the career manager as a payable fee of its own ({owned.Fees.Debt.Units:F1} units for {ownedDumped:F1} kg), "
                    + $"told once after its hopper is shut ({(told.Count > 0 ? told[0] : "no notice")}), and not added to the ignored meter");

                // Saved with the engine's fire, and back from the save; a save without it owes nothing.
                var saved = owned.GetSaveStateData();
                var reloaded = Pan();
                reloaded.SetSaveStateData(saved);
                var none = Pan();
                none.Fees.Debt.Add(5.0);
                none.SetSaveStateData(new JObject());
                Check(Math.Abs(((float?)saved[OwnedEngineDebt.SaveKey] ?? 0f) - ownedDumped) < .0001f
                      && Math.Abs(reloaded.Fees.Debt.Units - ownedDumped) < .0001f && none.Fees.Debt.Units == 0f
                      && ordinary.GetSaveStateData()[OwnedEngineDebt.SaveKey] == null,
                    "an owned engine's fee at the career manager is saved with its fire and restored from the save; a save without one owes nothing");

                // Paid at the career manager: nothing owed, nothing saved, listed still.
                owned.Fees.Debt.Settle();
                Check(owned.Fees.Debt.Units == 0f && owned.GetSaveStateData()[OwnedEngineDebt.SaveKey] == null,
                    "paying an owned engine's fee at the career manager clears what it owes");
                told.Clear();
                listed.Clear();

                // One fee an engine, by its ID: an engine rebuilt where it stands keeps it and is listed once.
                OwnedEngineDebt.ForgetAll();
                var first = OwnedEngineDebt.For("L-022", DV.ThingTypes.TrainCarType.LocoSteamHeavy);
                first.Add(10.0);
                var rebuilt = OwnedEngineDebt.For("L-022", DV.ThingTypes.TrainCarType.LocoSteamHeavy);
                rebuilt.Restore(10f);
                var other = OwnedEngineDebt.For("L-023", DV.ThingTypes.TrainCarType.LocoSteamHeavy);
                Check(ReferenceEquals(first, rebuilt) && rebuilt.Units == 10f && listed.Count == 1 && OwnedEngineDebt.Find("L-022") == first
                      && !ReferenceEquals(first, other) && other.Units == 0f && OwnedEngineDebt.Find("L-024") == null
                      && first.ID == "L-022 environmental" && !first.Add(double.NaN) && !first.Add(-1.0) && first.Units == 10f,
                    "an engine's fee at the career manager is kept by its ID, so an engine rebuilt where it stands keeps it and is listed once");
                OwnedEngineDebt.ForgetAll();
                listed.Clear();

                var free = Pan();
                free.EmptyAshpan(1f, .1f, atServiceTrack: true);
                for (var i = 0; i < 300; i++) free.Fees.Tick(.02f);
                Check(told.Count == 0 && free.Fees.Debt.Units == 0f && free.Model.Ashpan < 50f && P(free, "COAL_ENV_DAMAGE_METER").Value == 12f,
                    "an owned engine dumping at a service track owes nothing");

                // Town smoke on an owned engine: the same units, at the career manager.
                var smoky = Pan();
                var meter = P(smoky, "COAL_ENV_DAMAGE_METER");
                var flow = smoky.SmokeFees.Assess(240, meter, SmokeDistrict.CitySouth, 1, true, false, 2f);
                for (var t = 0f; t < 3f; t += .02f) smoky.Fees.Tick(.02f);
                Check(flow.Fee == 100 && smoky.SmokeFees.Model.State.Charged == 100 && meter.Value == 12f
                      && Math.Abs(smoky.Fees.Debt.Units - 50f) < .0001f && told.Count == 1
                      && told[0] == PenaltyBill.Notice(PenaltyFee.TownSmoke, 100.0 / 2.0 * 3.6),
                    $"an owned engine's town-smoke fee is owed at the career manager (50 units, told as $180 at $3.60) and not added to the meter (fee {flow.Fee}, charged {smoky.SmokeFees.Model.State.Charged}, meter {meter.Value}, owed {smoky.Fees.Debt.Units}, told {string.Join(", ", told)})");
                told.Clear();
                OwnedEngineFees.UnitPriceOverride = 0f;
                var unpriced = Pan();
                var noFlow = unpriced.SmokeFees.Assess(240, P(unpriced, "COAL_ENV_DAMAGE_METER"), SmokeDistrict.CitySouth, 1, true, false, 2f);
                unpriced.EmptyAshpan(1f, .1f, atServiceTrack: false);
                for (var t = 0f; t < 3f; t += .02f) unpriced.Fees.Tick(.02f);
                Check(noFlow.Fee == 0 && unpriced.SmokeFees.Model.State.Charged == 0 && told.Count == 0 && unpriced.Fees.Debt.Units == 0f,
                    "without a price an owned engine's fee is not recorded, as on the stock meter");
                OwnedEngineFees.UnitPriceOverride = 3.6f;

                // The live route: owned engines only, in a career, never a guest.
                OwnedEngineFees.RouteOverride = null;
                TrainCar Car(bool unique)
                {
                    var car = (TrainCar)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TrainCar));
                    AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(car, new IntPtr(1));
                    car.uniqueCar = unique;
                    return car;
                }
                Net.ClientCheck = () => false;
                Upgrades.Fittings.InCareerOverride = true;
                var ownedRoute = new OwnedEngineFees(Car(true)).Route;
                var ordinaryRoute = new OwnedEngineFees(Car(false)).Route;
                var noCar = new OwnedEngineFees(null).Route;
                Upgrades.Fittings.InCareerOverride = false;
                var sandbox = new OwnedEngineFees(Car(true)).Route;
                Upgrades.Fittings.InCareerOverride = true;
                Net.ClientCheck = () => true;
                var guest = new OwnedEngineFees(Car(true)).Route;
                Check(ownedRoute == PenaltyRoute.Kiosk && ordinaryRoute == PenaltyRoute.StockMeter && noCar == PenaltyRoute.StockMeter
                      && sandbox == PenaltyRoute.StockMeter && guest == PenaltyRoute.None,
                    "only an owned (unique) engine in a career owes at the career manager; ordinary engines and sandbox keep the stock meter, and a guest bills nothing");
                Net.ClientCheck = () => false;

                // DvMp: a guest simulating an engine bills it, its fees at the career manager going to the host.
                var session = Net.SessionCheck;
                var feeSender = Net.FeeSender;
                var plantSender = Net.PlantFeeSender;
                try
                {
                    told.Clear();
                    var sentUnits = new List<double>();
                    var sentPlant = new List<(float, float)>();
                    Net.SessionCheck = () => true;
                    Net.GuestCheck = () => true;
                    Net.SimulatedHereCheck = _ => true;
                    Net.FeeSender = (_, units) => { sentUnits.Add(units); return true; };
                    Net.PlantFeeSender = (_, steam, hot) => { sentPlant.Add((steam, hot)); return true; };
                    var ownerOwned = new OwnedEngineFees(Car(true)).Route;
                    var ownerOrdinary = new OwnedEngineFees(Car(false)).Route;
                    Net.SimulatedHereCheck = _ => false;
                    var follower = new OwnedEngineFees(Car(true)).Route;
                    Net.SimulatedHereCheck = _ => true;

                    OwnedEngineFees.RouteOverride = _ => PenaltyRoute.Kiosk;
                    var guestOwned = Pan();
                    guestOwned.Fees.Debt.Add(5.0);
                    guestOwned.SetSaveStateData(new JObject { ["rfAshpan"] = 50f, ["coalEnvDmg"] = 12f, [OwnedEngineDebt.SaveKey] = 1f });
                    var keptThroughHandoff = guestOwned.Fees.Debt.Units == 5f;
                    guestOwned.EmptyAshpan(1f, .1f, atServiceTrack: false);
                    var guestDumped = 50f - guestOwned.Model.Ashpan;
                    for (var t = 0f; t < 5f; t += .02f) guestOwned.Fees.Tick(.02f);
                    var guestTold = told.Count;
                    told.Clear();
                    var plant = PlantFee.Charge(null, 10f, 4f);

                    Net.GuestCheck = () => false;
                    var hostAdded = guestOwned.Fees.AddFromOwner(2.5) && guestOwned.Fees.Debt.Units == 7.5f && !guestOwned.Fees.AddFromOwner(double.NaN);
                    OwnedEngineFees.RouteOverride = _ => PenaltyRoute.StockMeter;
                    var hostRefused = !guestOwned.Fees.AddFromOwner(1.0) && guestOwned.Fees.Debt.Units == 7.5f;
                    Check(ownerOwned == PenaltyRoute.Kiosk && ownerOrdinary == PenaltyRoute.StockMeter && follower == PenaltyRoute.None
                          && keptThroughHandoff && guestDumped > 0f && sentUnits.Count == 1 && Math.Abs(sentUnits[0] - guestDumped) < .0001
                          && guestOwned.Fees.Debt.Units == 7.5f && P(guestOwned, "COAL_ENV_DAMAGE_METER").Value == 12f && guestTold == 1
                          && sentPlant.Count == 1 && sentPlant[0] == (10f, 4f) && plant.Water == 0f && hostAdded && hostRefused,
                        $"under DvMp a guest owner bills its engine: an owned one's fee at the career manager goes to the host ({(sentUnits.Count > 0 ? sentUnits[0] : 0):F1} units for {guestDumped:F1} kg) and is told here, "
                        + "the plant's bill too; the host adds it to its own engine's fee where it bills one, and a handoff's save leaves the host's fees as they are");
                }
                finally
                {
                    Net.SessionCheck = session;
                    Net.FeeSender = feeSender;
                    Net.PlantFeeSender = plantSender;
                    Net.ClientCheck = () => false;
                    OwnedEngineFees.RouteOverride = null;
                    told.Clear();
                    OwnedEngineDebt.ForgetAll();
                }

                // Nothing gathering, nothing allocated each tick.
                var counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.Static);
                if (counter != null)
                {
                    var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
                    var idle = new OwnedEngineFees(Car(false));
                    for (var i = 0; i < 1000; i++) idle.Tick(.02f);
                    var before = allocated();
                    for (var i = 0; i < 10000; i++) idle.Tick(.02f);
                    var bytes = allocated() - before;
                    Check(bytes == 0, "an engine's penalty fees allocate " + bytes + " bytes a tick with nothing gathering under Mono");
                }
            }
            finally
            {
                OwnedEngineFees.RouteOverride = routeOverride;
                OwnedEngineFees.UnitPriceOverride = priceOverride;
                OwnedEngineFees.NoticeOverride = noticeOverride;
                OwnedEngineDebt.RegisterOverride = registerOverride;
                OwnedEngineDebt.ForgetAll();
                Upgrades.Fittings.InCareerOverride = career;
                Net.ClientCheck = client;
            }
        }

        // The session's display rule, without Unity's native drawing or live networking.
        private static void CheckHudPolicy()
        {
            var settings = RealisticFiring.Main.Settings;
            var client = Net.ClientCheck;
            var session = Net.SessionCheck;
            try
            {
                var local = new Settings { ShowOverlay = true, OverlayPage = 1, ShowFiremanStatus = true,
                    ShowAimLabel = true, ShowAimKeypad = true };
                RealisticFiring.Main.Settings = local;
                Net.SessionCheck = () => true;
                Net.ClientCheck = () => true;
                HudPolicy.Reset();
                HudPolicy.Receive(true);
                FireOverlay.Step(local);
                var panel = new FiremanPanel();
                panel.SetOpen(true);
                // Restricted drawing must return before touching Unity or a
                // model, including the full F7 panel and the aiming grid.
                new FireOverlay().Draw(null, 0f);
                new FireOverlay().DrawOil(null);
                panel.Draw(null);
                AimKeypad.Draw(default);
                Check(HudPolicy.Hidden && !panel.Open && local.ShowOverlay && local.OverlayPage == 1
                    && local.ShowFiremanStatus && local.ShowAimLabel && local.ShowAimKeypad,
                    "the host hides RF displays and input without overwriting local preferences");
                HudPolicy.Receive(false);
                panel.SetOpen(true);
                Check(!HudPolicy.Hidden && panel.Open, "live policy changes restore local displays and controls");
                HudPolicy.Receive(true);
                Net.SessionCheck = () => false;
                Check(!HudPolicy.Hidden, "leaving multiplayer restores local display choices");
                Net.SessionCheck = () => true;
                HudPolicy.Reset();
                Check(HudPolicy.Hidden, "a rejoining client waits for the new host's policy");
                Net.ClientCheck = () => false;
                local.HostHidesHud = true;
                Check(HudPolicy.Hidden, "the host's display restriction applies to the host too");
                local.HostHidesHud = false;
                Check(!HudPolicy.Hidden, "the host can lift the restriction live");
                var shape = Multiplayer.Integration.Shape();
                local.HostHidesHud = true;
                Check(shape.Contains(SessionHudPolicy.Protocol) && Multiplayer.Integration.Shape() == shape,
                    "HUD support is required at join, while the host's live choice is not a local-settings mismatch");
                foreach (var hide in new[] { false, true })
                {
                    using (var stream = new MemoryStream())
                    {
                        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                            new Multiplayer.HudPolicyPacket { Hidden = hide }.Serialize(writer);
                        stream.Position = 0;
                        var packet = new Multiplayer.HudPolicyPacket();
                        using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true)) packet.Deserialize(reader);
                        Check(packet.Hidden == hide && stream.Position == stream.Length, "the HUD policy packet round-trips " + hide);
                    }
                }
            }
            finally
            {
                RealisticFiring.Main.Settings = settings;
                Net.ClientCheck = client;
                Net.SessionCheck = session;
                HudPolicy.Reset();
            }
        }

        // The setting that has the lighter light laid coal as the stock game
        // does (kadengamesj, 2026-11-14): the stock request lights a dry,
        // laid bed with it on, and never a wet one.
        private static void CheckLighterLightsCoal(FireboxDefinition def, SimGameParams gameParams, Port air)
        {
            var settings = RealisticFiring.Main.Settings;
            try
            {
                RealisticFiring.Main.Settings.LighterLightsCoal = true;
                var dry = Create(def, gameParams);
                dry.GetAllPortReferences().Single(r => r.id == $"{Id}.AIR_FLOW").SetPortReference(air);
                P(dry, "IGNITION_EXT_IN").ExternalValueUpdate(1f);
                dry.Tick(0.02f);
                Check(P(dry, "FIRE_ON").Value == 0f && P(dry, "IGNITION_EXT_IN").Value == 0f,
                    "with the lighter setting on, a request on an empty grate lights nothing and resets");
                // Laid first: the request is checked before a delivery in the same tick lands.
                P(dry, "COAL_CONTROL_EXT_IN").Value += 9f;
                dry.Tick(0.02f);
                Check(P(dry, "FIRE_ON").Value == 0f && dry.Model.CoalMass > 8f, "laid coal does not light itself");
                P(dry, "IGNITION_EXT_IN").ExternalValueUpdate(1f);
                dry.Tick(0.02f);
                Check(P(dry, "FIRE_ON").Value == 1f && dry.Model.FireOn && P(dry, "IGNITION_EXT_IN").Value == 0f,
                    "with the lighter setting on, the stock request lights laid coal and resets");
                // Five seconds: at a dead boiler the game's Steam Startup burns
                // the box up to 25 times as fast, and this draft takes 9 kg in 20 s.
                for (var i = 0; i < 250; i++)
                    dry.Tick(0.02f);
                Check(P(dry, "FIRE_ON").Value == 1f && dry.Model.BurningMass > 0.5f && P(dry, "HEAT").Value > 0f,
                    $"the lit coal catches ({dry.Model.BurningMass:F1} kg burning after 5 s)");

                var wet = Create(def, gameParams);
                wet.GetAllPortReferences().Single(r => r.id == $"{Id}.AIR_FLOW").SetPortReference(air);
                wet.GetAllPortReferences().Single(r => r.id == $"{Id}.INTAKE_WATER_CONTENT").SetPortReference(
                    new Port("water", new PortDefinition(PortType.READONLY_OUT, PortValueType.STATE, "WATER"), 0.8f));
                P(wet, "COAL_CONTROL_EXT_IN").Value += 9f;
                wet.Tick(0.02f);
                P(wet, "IGNITION_EXT_IN").ExternalValueUpdate(1f);
                wet.Tick(0.02f);
                Check(P(wet, "FIRE_ON").Value == 0f && !wet.Model.FireOn, "with the lighter setting on, a drowned grate does not light");
            }
            finally
            {
                RealisticFiring.Main.Settings = settings;
                RealisticFiring.Main.Settings.LighterLightsCoal = false;
            }
        }

        private static void CheckOilIgnitionBinding()
        {
            // Patching Fire here runs its Shader.PropertyToID static
            // initializer, which requires native Unity. Check the real
            // getter/field and postfix signature without running it.
            var getter = AccessTools.PropertyGetter(typeof(Fire), nameof(Fire.IgnitionAllowed));
            var controller = AccessTools.Field(typeof(Fire), "fireboxController");
            var postfix = AccessTools.Method(typeof(Patches.OilIgnitionPatch), "Postfix");
            var parameters = postfix.GetParameters();
            Check(getter?.ReturnType == typeof(bool) && controller?.FieldType == typeof(DV.Simulation.Cars.FireboxSimController)
                && parameters.Length == 3 && parameters[0].ParameterType == typeof(Fire)
                && parameters[1].ParameterType == typeof(bool).MakeByRefType()
                && parameters[2].Name == "___fireboxController" && parameters[2].ParameterType == controller.FieldType,
                "the oil lighter's stock getter, controller field and postfix signature match (native binding not run)");
            const string id = "RealisticFiring.AdapterCheck.OilIgnition";
            var harmony = new Harmony(id);
            try
            {
                harmony.CreateClassProcessor(typeof(Patches.EngineTimingPatch)).Patch();
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(ReciprocatingSteamEngine), nameof(ReciprocatingSteamEngine.Tick)))
                    ?.Owners.Contains(id) == true, "the engine timing prefix and postfix bind with per-call state");
            }
            finally { harmony.UnpatchAll(id); }
        }

        // Ace's host log (2026-11-11): a guest whose hello came before the
        // Multiplayer mod's join was named as unanswered in the main menu,
        // after the server had stopped. The add-on's own wiring of its
        // HelloWatch (the watch itself is in the Core tests), through
        // reflection: the Multiplayer API's types are the add-on's alone.
        private static void CheckHelloWatch()
        {
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
            var integration = typeof(Multiplayer.Integration);
            var hellos = integration.GetField("Hellos", hidden)?.GetValue(null);
            if (hellos == null)
            {
                Check(false, "the multiplayer add-on keeps its guests' hellos in a HelloWatch");
                return;
            }
            var watch = hellos.GetType();
            void Call(string name, params object[] args) => watch.GetMethod(name).Invoke(hellos, args);
            int Waiting() => (int)watch.GetProperty("Waiting").GetValue(hellos);
            try
            {
                Call("Heard", (byte)7);
                Call("Joined", (byte)7, null, 0u);
                var heardFirst = Waiting() == 0;
                Call("Joined", (byte)8, null, 0u);
                integration.GetMethod("OnServerStopped", hidden).Invoke(null, null);
                var stopped = Waiting() == 0;
                Call("Joined", (byte)9, null, 0u);
                integration.GetMethod("TellOfUnheard", hidden).Invoke(null, new object[] { 100u });
                var menu = Waiting() == 0;
                var subscribes = PatchProcessor.GetOriginalInstructions(integration.GetMethod("HearServerStopped", hidden))
                    .Any(i => i.operand is MethodInfo m && m.Name == "add_ServerStopped" && m.DeclaringType?.FullName == "MPAPI.MultiplayerAPI");
                var started = PatchProcessor.GetOriginalInstructions(integration.GetMethod("Start", BindingFlags.Public | BindingFlags.Static))
                    .Any(i => i.operand is MethodInfo m && m.Name == "HearServerStopped");
                Check(heardFirst && stopped && menu && subscribes && started,
                    "a guest heard before the join is not awaited, the server's stop clears the wait, and nobody is named outside a session" +
                    $" (heard first {heardFirst}, stop {stopped}, menu {menu}, subscribed {subscribes && started})");
            }
            finally
            {
                Call("Clear");
            }
        }

        // A guest's request that the host stock a supply place (2026-11-12):
        // carried as written, its untrusted name cut to length.
        private static void CheckSupplyRequest()
        {
            var sent = new Multiplayer.StartingSupplyPacket { Site = "shed T_MF_1", X = 1234.5f, Y = 120.25f, Z = -6789.75f, Yaw = 271.5f };
            var read = new Multiplayer.StartingSupplyPacket();
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) sent.Serialize(writer);
                stream.Position = 0;
                using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true)) read.Deserialize(reader);
                Check(read.Site == sent.Site && read.X == sent.X && read.Y == sent.Y && read.Z == sent.Z && read.Yaw == sent.Yaw
                      && stream.Position == stream.Length, "a guest's supply place request carries its place, spot and turn");
            }
            var longer = new Multiplayer.StartingSupplyPacket { Site = new string('x', 5000) };
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) longer.Serialize(writer);
                stream.Position = 0;
                var cut = new Multiplayer.StartingSupplyPacket();
                using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true)) cut.Deserialize(reader);
                Check(cut.Site.Length == Multiplayer.StartingSupplyPacket.MaxSite, "a supply place request's name is cut to length");
            }
        }

        private static void CheckStandSync(Assembly multiplayer)
        {
            const string harmonyId = "RealisticFiring.AdapterCheck.StandHoses";
            // Written and read back as the Multiplayer mod carries them.
            void RoundTrip(string name, Action<BinaryWriter> write, Action<BinaryReader> read)
            {
                using (var stream = new MemoryStream())
                {
                    using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
                        write(writer);
                    stream.Position = 0;
                    using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true))
                        read(reader);
                    Check(stream.Position == stream.Length, $"a {name} reads back to its last byte");
                }
            }
            var sent = new Multiplayer.StandPlugPacket
            {
                Stand = "SM-A-02-P at 26.3", Place = (byte)Shed.PlugPlace.Held, Holder = 3, Car = 4711,
                Position = new UnityEngine.Vector3(1.5f, -2f, 12800.25f), Rotation = new UnityEngine.Quaternion(0f, 0.6f, 0f, 0.8f),
                Settled = true, PoseOnly = true, Seq = 65535,
            };
            var got = new Multiplayer.StandPlugPacket();
            RoundTrip(nameof(Multiplayer.StandPlugPacket), sent.Serialize, got.Deserialize);
            Check(got.Stand == sent.Stand && got.Place == sent.Place && got.Holder == 3 && got.Car == 4711
                  && got.Position == sent.Position && got.Rotation.y == 0.6f && got.Rotation.w == 0.8f && got.Settled && got.PoseOnly && got.Seq == 65535,
                "a stand's plug packet carries its stand, count, place, holder, engine, pose, and flags");
            var valve = new Multiplayer.StandValvePacket();
            RoundTrip(nameof(Multiplayer.StandValvePacket), new Multiplayer.StandValvePacket { Stand = "HB-T1-03", Value = 0.37f, Seq = 12 }.Serialize, valve.Deserialize);
            Check(valve.Stand == "HB-T1-03" && valve.Value == 0.37f && valve.Seq == 12, "a stand's valve packet carries its stand, count, and opening");
            Check(Shed.ShedNet.Newer(1, 0) && Shed.ShedNet.Newer(0, 65535) && Shed.ShedNet.Newer(10, 65000) && !Shed.ShedNet.Newer(5, 5)
                  && !Shed.ShedNet.Newer(65535, 0) && !Shed.ShedNet.Newer(4, 9),
                "a later word on a stand counts higher, wrapping past 65535, so one delivered late is dropped");

            var report = Multiplayer.StandSync.Report(sent);
            var notANumber = Multiplayer.StandSync.Report(new Multiplayer.StandPlugPacket { Stand = "x", Position = new UnityEngine.Vector3(float.NaN, 0f, 0f) });
            var noTurn = Multiplayer.StandSync.Report(new Multiplayer.StandPlugPacket { Stand = "x", Rotation = new UnityEngine.Quaternion(0f, 0f, 0f, 0f) });
            var noPlace = Multiplayer.StandSync.Report(new Multiplayer.StandPlugPacket { Stand = "x", Place = 9 });
            var noStand = Multiplayer.StandSync.Report(new Multiplayer.StandPlugPacket { Stand = new string('x', 200) });
            Check(report.HasValue && report.Value.Place == Shed.PlugPlace.Held && report.Value.Car == 4711 && report.Value.Seq == 65535
                  && !notANumber.HasValue && !noTurn.HasValue && !noPlace.HasValue && !noStand.HasValue,
                "a stand's plug packet is read into a report, and one not a number, unturned, of no place, or of no stand is dropped");

            Shed.PlugReport At(Shed.PlugPlace place, byte holder = 0, ushort car = 0, bool settled = false, float x = 0f) =>
                new Shed.PlugReport { Place = place, Holder = holder, Car = car, Settled = settled, Position = new UnityEngine.Vector3(x, 0f, 0f) };
            Check(At(Shed.PlugPlace.Held, 1).SamePlace(At(Shed.PlugPlace.Held, 1, x: 5f))
                  && !At(Shed.PlugPlace.Held, 1).SamePlace(At(Shed.PlugPlace.Held, 2))
                  && !At(Shed.PlugPlace.InEngine, car: 7).SamePlace(At(Shed.PlugPlace.InEngine, car: 8))
                  && At(Shed.PlugPlace.Loose, settled: true).SamePlace(At(Shed.PlugPlace.Loose, x: 3f))
                  && At(Shed.PlugPlace.OnStand, holder: 4).SamePlace(At(Shed.PlugPlace.OnStand)),
                "a plug's place is its holder for a held one and its engine for one plugged in, its pose aside");

            Shed.ShedNet.OriginShift = () => UnityEngine.Vector3.zero;
            Check(Shed.ShedNet.HostPlug("no such stand", At(Shed.PlugPlace.Held, 2), false, 2, UnityEngine.Vector3.zero, out _) == Shed.Relay.None
                  && Shed.ShedNet.HostValve("no such stand", 1f, 1, 2, UnityEngine.Vector3.zero, out _, out _) == Shed.Relay.None,
                "the host passes on nothing for a stand it has not built");
            Shed.ShedNet.ClientValve("not built yet", 0.5f, 3);
            Shed.ShedNet.ClientPlug("not built yet", At(Shed.PlugPlace.Loose, settled: true), false);
            Shed.ShedNet.Reset();
            Check(true, "a client keeps the host's word for a stand not built yet, and forgets it as a session ends");
            var (session, sender, guest) = (Shed.ShedNet.SessionCheck, Shed.ShedNet.PlugSender, Net.ClientCheck);
            try
            {
                var early = (System.Collections.IDictionary)AccessTools.Field(typeof(Shed.ShedNet), "EarlyValves").GetValue(null);
                Shed.ShedNet.PlugSender = (_, __, ___) => { };
                Shed.ShedNet.SessionCheck = () => true;
                Net.ClientCheck = () => true;
                Shed.ShedNet.Update();
                Shed.ShedNet.ClientValve("not built yet", 0.5f, 3);
                Shed.ShedNet.Update();
                var during = early.Count;
                Shed.ShedNet.SessionCheck = () => false;
                Shed.ShedNet.Update();
                Check(during == 1 && early.Count == 0, "a session that ends with no stand up here takes its words with it");
            }
            finally
            {
                (Shed.ShedNet.SessionCheck, Shed.ShedNet.PlugSender, Net.ClientCheck) = (session, sender, guest);
            }

            // Our reach check goes before the game's PropHose.Update, which
            // the Multiplayer mod rewrites for the hoses it networks; its
            // other hose patches are why a client's stands start loose.
            var update = AccessTools.Method(typeof(PropHose), "Update");
            var patches = new[] { "Multiplayer.Patches.World.PropHosePatch:OnEnable", "Multiplayer.Patches.World.PropHosePatch:Update",
                "Multiplayer.Patches.World.PluggableObjectPatch:Awake" };
            Check(patches.All(p => multiplayer.GetType(p.Split(':')[0])?.GetMethod(p.Split(':')[1], BindingFlags.Public | BindingFlags.Static) != null),
                "the installed Multiplayer mod still skips a hose's own snap home on clients and rewrites its reach check");
            try
            {
                new HarmonyLib.Harmony(harmonyId).Patch(update, prefix: new HarmonyLib.HarmonyMethod(typeof(Shed.StandHoseReachPatch), "Prefix"));
                Check(HarmonyLib.Harmony.GetPatchInfo(update)?.Prefixes.Any(p => p.owner == harmonyId) == true,
                    "a stand hose's reach check patches the game's PropHose.Update");
            }
            catch (Exception e)
            {
                Check(false, "a stand hose's reach check: " + e.GetBaseException().Message);
            }
            finally
            {
                new HarmonyLib.Harmony(harmonyId).UnpatchAll(harmonyId);
            }
        }

        private static void CheckMultiplayerCabHooks(string path)
        {
            var modFolder = Path.GetDirectoryName(path);
            var gameFolder = Path.GetDirectoryName(Path.GetDirectoryName(modFolder));
            // Resolve game/mod dependencies without adding the game's
            // mscorlib to MONO_PATH and replacing Mono's own core library.
            ResolveEventHandler resolve = (_, request) =>
            {
                var name = new AssemblyName(request.Name).Name;
                if (name == "mscorlib" || name == "netstandard" || name.StartsWith("System", StringComparison.Ordinal))
                    return null;
                foreach (var folder in new[] { modFolder, Path.Combine(gameFolder, "DerailValley_Data", "Managed") })
                {
                    var file = Path.Combine(folder, name + ".dll");
                    if (File.Exists(file))
                        return Assembly.LoadFrom(file);
                }
                return null;
            };
            AppDomain.CurrentDomain.AssemblyResolve += resolve;
            try
            {
                var assembly = Assembly.LoadFrom(path);
                CheckHudPolicy();
                MakerFitChecks.RunMultiplayerShape(Check);
                GuestChecks.Run(Check);
                SnapshotOrderChecks.Run(Check);
                SessionSettingsChecks.Run(Check);
                PerLocoUpgradesChecks.RunWithMultiplayer(assembly, Check);
                CabooseStoveChecks.RunWithMultiplayer(Check);
                var type = assembly.GetType("Multiplayer.Components.Networking.Train.NetworkedTrainCar", throwOnError: true);
                MultiplayerCabChecks.Run(type, Check);
                CheckStandSync(assembly);
                CheckHelloWatch();
                CheckSupplyRequest();
                // The installed Multiplayer (0.1.16) applies no item changes: each player's crates and tins are their
                // own (Ace, DV Discord, 2026-11-19: guests saw none). A later one that does is reported, not failed.
                var shared = Multiplayer.ItemSharing.Shared(out var why);
                var version = assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false)
                    .OfType<AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "?";
                Check(version.StartsWith("0.1.16") ? !shared && why.Contains("empty") : true,
                    $"Multiplayer {version.Split('+')[0]}: {(shared ? "it shares world items; a guest's crates and tins are the host's" : $"it shares no world items ({why}); each player's crates and tins are their own")}");
                MultiplayerStokerChecks.Run(assembly, Check);
            }
            catch (Exception e)
            {
                Check(false, "Multiplayer cab compatibility: " + e.GetBaseException().Message);
            }
            finally
            {
                AppDomain.CurrentDomain.AssemblyResolve -= resolve;
            }
        }

        private static void CheckJk3Firebox(SimGameParams gameParams)
        {
            // Lilla and Cruzer's JK3 1.0.1 release bundle (2026-10-10).
            // Keep its smaller firebox and tender consumption, rather than
            // substituting the S060's or S282's figures.
            var def = new FireboxDefinition
            {
                ID = Id,
                maxCoalCapacity = 70f,
                burnTime = 200f,
                efficiencyAtMaxCombustion = 0.5f,
                coalDumpRate = 4f,
                combustionRateSmoothTime = 5f,
                temperatureSmoothTime = 15f,
                startupMaxPressure = 13f,
            };
            var stock = new Firebox(def);
            var fire = Create(def, gameParams);
            Check(FireboxRegistry.SupportedLiveries.Contains("Jk3A") && !FireboxRegistry.SupportedLiveries.Contains("Jk3B"),
                "the JK3 engine gets a realistic firebox; its tender does not");
            // A held engine comes out of both tables on a release branch.
            Check(RealisticFiring.Visuals.PlainFireboxWalls.Tones.Keys.All(FireboxRegistry.SupportedLiveries.Contains),
                "each box taken with plain walls (its maker's walls black) is a fitted engine's");
            Check(Describe(stock) == Describe(fire), "the JK3 firebox preserves its stock ports and defaults");
            Check(fire.Model.Parameters.MaxCoalCapacity == 70f && fire.Model.Parameters.BurnTime == 200f,
                "the JK3 keeps its 70 kg firebox and 200 s burn time");

            fire.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 30f, ["coalEnvDmg"] = 12f });
            var pileMass = ShovelSize.PileCapacity(3f, ShovelSize.StandardShovelChunks, 1.8f);
            P(fire, "COAL_CONTROL_EXT_IN").Value += pileMass / 1.8f;
            Check(Math.Abs(P(fire, "COAL_LEVEL").Value - 33f) < 1e-4f && P(fire, "COAL_CONTROL_EXT_IN").Value == 0f,
                "a JK3 shovelful takes 5.4 tender kg and lands 3 kg on the grate");

            var saved = fire.GetSaveStateData();
            stock.SetSaveStateData(saved);
            Check(stock.GetSaveStateData().Value<float>("coalMass") == 33f
                  && stock.GetSaveStateData().Value<bool>("fireOn")
                  && stock.GetSaveStateData().Value<float>("coalEnvDmg") == 12f,
                "the stock JK3 firebox can load the realistic fire's coal, ignition, and damage state");

            var character = FireboxCharacters.ForLivery("Jk3A");
            var jk3 = new FireModel(fire.Model.Parameters) { Character = character.Grate, GrateArea = 1.430f };
            var smallSwitcher = new FireModel(fire.Model.Parameters) { Character = FireboxCharacters.ForLivery("LocoS060").Grate, GrateArea = 1.430f };
            var typical = new FireModel(fire.Model.Parameters) { GrateArea = 1.430f };
            float Pull(FireModel model) => model.DraftWeight(GrateZone.Front) / model.DraftWeight(GrateZone.UnderDoor);
            // With no arch asserted the JK3 draws forward; the arched S060 a
            // little harder at the back, a typical sealed arch more so.
            Check(Pull(jk3) > 1f && Pull(smallSwitcher) < 1f && Pull(typical) < Pull(smallSwitcher) && !character.PrototypeSlope.HasValue,
                $"the level JK3 grate draws moderately forward (front/back {Pull(jk3):F2}); the S060's arched box a little to the back ({Pull(smallSwitcher):F2}), a typical sealed arch more ({Pull(typical):F2})");

            float FreshRound(FireModel model)
            {
                model.Restore(fireOn: true, coalMass: 35f);
                var inputs = new FireInputs { AirFlow = 0.5f * model.Parameters.MaxCombustionRate * FireModel.AirPerCoal,
                    StartupMultiplier = 1f, BoilerTemperature = 180f };
                for (var t = 0f; t < 60f; t += 0.02f)
                    model.Step(0.02f, inputs);
                model.AddCoalEvenly(17.5f);
                for (var t = 0f; t < 10f; t += 0.02f)
                    model.Step(0.02f, inputs);
                return model.SootDensity;
            }
            var jk3Smoke = FreshRound(jk3);
            var switcherSmoke = FreshRound(smallSwitcher);
            var typicalSmoke = FreshRound(typical);
            Check(jk3Smoke > typicalSmoke && jk3Smoke < switcherSmoke,
                $"a fresh JK3 round smokes more than the typical box, less than the S060 profile (soot {jk3Smoke:F2}, typical {typicalSmoke:F2}, S060 {switcherSmoke:F2})");
        }

        // The realistic injector against a stock boiler with the S282's figures.
        private static void CheckInjector(SimGameParams gameParams)
        {
            var lever = new Port("injector", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var mechanical = new Port("axlePump", new PortDefinition(PortType.OUT, PortValueType.CONTROL, "OUT"));
            var tenderWater = new Port("tender", new PortDefinition(PortType.READONLY_OUT, PortValueType.WATER, "AMOUNT"), 40000f);
            var consumed = new Port("tender", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.WATER, "CONSUME_EXT_IN"));

            Boiler NewBoiler(float pressure, Port control)
            {
                var def = new BoilerDefinition
                {
                    ID = "boiler",
                    diameter = 1.7f,
                    length = 8.8f,
                    capacityMultiplier = 0.85f,
                    maxInjectorRate = 20f,
                    waterConsumptionMultiplier = 4f,
                    safetyValveOpeningPressure = 15f,
                    safetyValveClosingPressure = 14.8f,
                    spawnPressure = pressure,
                    spawnWaterLevel = 9000f,
                };
                var boiler = (Boiler)def.InstantiateImplementation();
                boiler.SetGameParams(gameParams);
                boiler.GetAllPortReferences().Single(r => r.id == "boiler.INJECTOR").SetPortReference(control);
                boiler.GetAllPortReferences().Single(r => r.id == "boiler.WATER").SetPortReference(tenderWater);
                boiler.GetAllPortReferences().Single(r => r.id == "boiler.WATER_CONSUMPTION").SetPortReference(consumed);
                return boiler;
            }

            // Runs the rig, collecting what it reports taken from the tender.
            float Run(InjectorRig rig, float seconds)
            {
                var taken = 0f;
                for (var t = 0f; t < seconds; t += 0.02f)
                {
                    consumed.Value = 0f;
                    rig.Simulate(0.02f);
                    taken += consumed.Value;
                    rig.BoilerVessel.Update();
                }
                return taken;
            }

            Check(!InjectorRig.TryCreate(null, NewBoiler(12f, mechanical), out var mechanicalNote) && mechanicalNote.Contains("stock"),
                "an injector driven by another component's output keeps the stock injector");
            Check(InjectorRig.TryCreate(null, NewBoiler(12f, lever), out var leverNote) && leverNote.Contains("realistic"),
                "an injector worked by a cab control gets the realistic injector");

            var hot = NewBoiler(12f, lever);
            InjectorRig.TryCreate(null, hot, out _);
            InjectorRig.TryGet(hot, out var rig);
            var massBefore = rig.BoilerVessel.mass;
            var pressureBefore = rig.BoilerVessel.pressure;
            lever.Value = 0.1f;
            var spilled = Run(rig, 0.5f);
            Check(rig.Flow.State == InjectorState.Priming && spilled > 0f && rig.BoilerVessel.mass <= massBefore,
                $"cracked at {pressureBefore:F0} bar it spills while priming ({spilled:F0} tender units in 0.5 s, nothing into the boiler)");
            Run(rig, 1.5f);
            lever.Value = 1f;
            var drawn = Run(rig, 3f);
            Check(rig.Flow.State == InjectorState.Working && rig.BoilerVessel.mass > massBefore + 10f
                  && rig.Flow.FeedTemperature > 55f && rig.Flow.FeedTemperature < 95f && drawn > 0f,
                $"primed and opened, it feeds the boiler ({rig.BoilerVessel.mass - massBefore:F0} kg in, {rig.Flow.WaterIn:F1} kg/s at {rig.Flow.FeedTemperature:F0} C, " +
                $"steam {rig.Flow.SteamUsed:F2} kg/s, pressure {pressureBefore:F1} -> {rig.BoilerVessel.pressure:F1} bar)");

            // An engine set up with its injector open to feed, as a save loads: it carries on.
            var loaded = NewBoiler(12f, lever);
            InjectorRig.TryCreate(null, loaded, out _);
            InjectorRig.TryGet(loaded, out var loadedRig);
            var loadedMass = loadedRig.BoilerVessel.mass;
            Run(loadedRig, 2f);
            Check(loadedRig.Flow.State == InjectorState.Working && loadedRig.Flow.OverflowSteam == 0f && loadedRig.BoilerVessel.mass > loadedMass,
                $"loaded with its injector open, it carries on feeding ({loadedRig.BoilerVessel.mass - loadedMass:F0} kg in 2 s)");

            var slammed = NewBoiler(12f, lever);
            InjectorRig.TryCreate(null, slammed, out _);
            InjectorRig.TryGet(slammed, out var slammedRig);
            slammedRig.EndResume();
            var slammedMass = slammedRig.BoilerVessel.mass;
            var slammedPressure = slammedRig.BoilerVessel.pressure;
            Run(slammedRig, 2f);
            Check(slammedRig.Flow.State == InjectorState.Broken && slammedRig.BoilerVessel.mass < slammedMass
                  && slammedRig.Flow.OverflowSteam > 0f && slammedRig.BoilerVessel.pressure < slammedPressure,
                $"opened wide before it primes, the jet breaks and blows boiler steam ({slammedMass - slammedRig.BoilerVessel.mass:F1} kg in 2 s, " +
                $"injector at {slammedRig.Flow.InjectorTemperature:F0} C)");

            lever.Value = 0.1f;
            var cold = NewBoiler(2f, lever);
            InjectorRig.TryCreate(null, cold, out _);
            InjectorRig.TryGet(cold, out var coldRig);
            var coldMass = coldRig.BoilerVessel.mass;
            var coldSpill = Run(coldRig, 3f);
            Check(coldRig.Flow.State == InjectorState.LowPressure && coldSpill > 0f && coldRig.BoilerVessel.mass <= coldMass,
                $"below its starting pressure it only spills water ({coldSpill:F0} tender units in 3 s)");

            lever.Value = 0f;
            var empty = NewBoiler(1f, lever);
            InjectorRig.TryCreate(null, empty, out _);
            InjectorRig.TryGet(empty, out var emptyRig);
            var emptyMass = emptyRig.BoilerVessel.mass;
            emptyRig.HandPumping = true;
            var pumpedFromTender = Run(emptyRig, 10f);
            emptyRig.HandPumping = false;
            var afterPump = emptyRig.BoilerVessel.mass;
            emptyRig.HoseIn = true;
            emptyRig.HoseOpening = 1f;
            var hoseFromTender = Run(emptyRig, 10f);
            var afterHose = emptyRig.BoilerVessel.mass;
            var wideOpen = afterHose - afterPump;
            emptyRig.HoseOpening = 0.5f;
            Run(emptyRig, 10f);
            var halfOpen = emptyRig.BoilerVessel.mass - afterHose;
            emptyRig.HoseOpening = 0f;
            var shutMass = emptyRig.BoilerVessel.mass;
            Run(emptyRig, 2f);
            var shutFilling = emptyRig.HoseFilling;
            emptyRig.HoseIn = false;
            Check(afterPump - emptyMass > 10f && pumpedFromTender > 0f && wideOpen > 100f && hoseFromTender == 0f
                  && halfOpen > 0.4f * wideOpen && halfOpen < 0.6f * wideOpen && emptyRig.BoilerVessel.mass == shutMass && !shutFilling,
                $"with no steam the hand pump lifts from the tender ({afterPump - emptyMass:F0} kg in 10 s) " +
                $"and the water hose fills from the mains ({wideOpen:F0} kg in 10 s, {halfOpen:F0} with its stand's valve half open, none shut)");

            rig.HoseIn = true;
            rig.HoseOpening = 1f;
            var hotMass = rig.BoilerVessel.mass;
            lever.Value = 0f;
            Run(rig, 2f);
            Check(rig.BoilerVessel.mass <= hotMass && !rig.HoseFilling, "a hose cannot fill a boiler under pressure");
            rig.HoseIn = false;
            rig.HoseOpening = 0f;

            // Its first water a plugging washes a cold boiler out (as the
            // hydrant key did), once until it is taken out and put back.
            var washed = NewBoiler(1f, lever);
            InjectorRig.TryCreate(null, washed, out _);
            InjectorRig.TryGet(washed, out var washedRig);
            var washedWater = BoilerWaterRig.Create(washed, null, BoilerWaterRig.Guard.FusiblePlug);
            washedWater.MeltPlug();
            washedRig.HoseIn = true;
            washedRig.HoseOpening = 1f;
            Run(washedRig, 0.1f);
            var renewedOnce = !washedWater.Plug.Melted && washedRig.TakeWashedOut() && !washedRig.TakeWashedOut();
            washedWater.MeltPlug();
            Run(washedRig, 0.1f);
            var keptWhileIn = washedWater.Plug.Melted;
            washedRig.HoseIn = false;
            washedRig.HoseOpening = 0f;
            Run(washedRig, 0.1f);
            washedRig.HoseIn = true;
            washedRig.HoseOpening = 1f;
            Run(washedRig, 0.1f);
            Check(renewedOnce && keptWhileIn && !washedWater.Plug.Melted && washedRig.TakeWashedOut(),
                "the hose's first water washes a cold boiler out (a melted plug renewed), once until the hose is taken out and put back");

            var plant = InjectorRig.PlantPressure;
            Check(InjectorRig.DirectSteamFlow(1f, 1f) == InjectorRig.DirectSteamMost && InjectorRig.DirectSteamFlow(0.5f, 1f) == 0.5f * InjectorRig.DirectSteamMost
                  && InjectorRig.DirectSteamFlow(1f, 0.8f * plant) < InjectorRig.DirectSteamMost && InjectorRig.DirectSteamFlow(1f, 0.8f * plant) > 0f
                  && InjectorRig.DirectSteamFlow(1f, plant) == 0f && InjectorRig.DirectSteamFlow(0f, 1f) == 0f,
                $"direct steam is choked at {InjectorRig.DirectSteamMost:F1} kg/s wide open below half the plant's pressure, " +
                $"{InjectorRig.DirectSteamFlow(1f, 0.8f * plant):F2} kg/s at 80 % of it, none at the plant's {InjectorRig.PlantGauge:F1} bar");

            var repaired = NewBoiler(1f, lever);
            InjectorRig.TryCreate(null, repaired, out _);
            InjectorRig.TryGet(repaired, out var hotRig);
            hotRig.HoseIn = true;
            hotRig.HoseHot = true;
            hotRig.HoseOpening = 1f;
            Run(hotRig, 1f);
            var hotFeed = hotRig.FeedTemperatureLastStep;
            hotRig.HoseOpening = 0f;
            hotRig.HoseSteam = 1f;
            var steamedFrom = hotRig.BoilerVessel.mass;
            var steamedFromPressure = hotRig.BoilerVessel.pressure;
            Run(hotRig, 300f);
            var steamedMass = hotRig.BoilerVessel.mass - steamedFrom;
            var steamedPressure = hotRig.BoilerVessel.pressure;
            Run(hotRig, 4000f);
            var settled = hotRig.BoilerVessel.pressure;
            Check(Math.Abs(hotFeed - InjectorRig.HotWaterTemperature) < 0.01f && steamedMass > 100f && steamedPressure > steamedFromPressure + 1f
                  && settled <= plant + 0.05f && settled > plant - 1f && hotRig.SteamRate < 0.3f,
                $"a repair stand fills at {hotFeed:F0} C, and its steam raises the boiler ({steamedFromPressure:F1} -> {steamedPressure:F1} bar and {steamedMass:F0} kg of water in 5 min, " +
                $"{settled:F2} bar of the plant's {plant:F2} after 72 min, then {hotRig.SteamRate:F2} kg/s)");

            var flooded = NewBoiler(1f, lever);
            InjectorRig.TryCreate(null, flooded, out _);
            InjectorRig.TryGet(flooded, out var floodedRig);
            floodedRig.HoseIn = true;
            floodedRig.HoseSteam = 1f;
            flooded.waterLevelReadOut.Value = 0.96f;
            var floodedMass = floodedRig.BoilerVessel.mass;
            Run(floodedRig, 2f);
            var heldOff = floodedRig.SteamFull && !floodedRig.Steaming && floodedRig.BoilerVessel.mass == floodedMass;
            flooded.waterLevelReadOut.Value = 0.93f;
            Run(floodedRig, 2f);
            var stillHeld = floodedRig.SteamFull;
            flooded.waterLevelReadOut.Value = 0.90f;
            Run(floodedRig, 2f);
            Check(heldOff && stillHeld && !floodedRig.SteamFull && floodedRig.Steaming && floodedRig.BoilerVessel.mass > floodedMass,
                $"the plant's steam is held off with the glass at {InjectorRig.SteamFullLevel:P0} and let in again once blown down below it");

            // Two guests on the hand pump: one letting go leaves the other
            // pumping (audit 2026-10-10: one boolean for every player).
            var shared = NewBoiler(1f, lever);
            InjectorRig.TryCreate(null, shared, out _);
            InjectorRig.TryGet(shared, out var sharedRig);
            sharedRig.RemotePump(1, true);
            sharedRig.RemotePump(2, true);
            sharedRig.RemotePump(1, false);
            var sharedMass = sharedRig.BoilerVessel.mass;
            Run(sharedRig, 2f);
            var stillPumped = sharedRig.BoilerVessel.mass > sharedMass;
            sharedRig.RemotePump(2, false);
            sharedRig.RemotePump(2, false);
            var stoppedMass = sharedRig.BoilerVessel.mass;
            Run(sharedRig, 2f);
            Check(stillPumped && !sharedRig.RemoteHandPumping && sharedRig.BoilerVessel.mass <= stoppedMass,
                "two guests on the hand pump: one letting go leaves the other pumping, and it stops when both have");

            // What a press of the hand pump's key is told, and the Water page's
            // row while it is held, by the rules its step follows (a Nexus
            // report, audit 2026-11-21: it seemed to do nothing, only too much
            // pressure ever said).
            lever.Value = 0f;
            var told = NewBoiler(1f, lever);
            InjectorRig.TryCreate(null, told, out _);
            InjectorRig.TryGet(told, out var toldRig);
            var notHeldRow = FireOverlay.HandPumpRow(toldRig);
            toldRig.HandPumping = true;
            Run(toldRig, 2f);
            var pumpingStop = toldRig.HandPumpStop;
            var pumpingRow = FireOverlay.HandPumpRow(toldRig);
            (HandPumpStop Stop, string Row, bool Gained) Held(InjectorRig held)
            {
                Run(held, 0.1f);
                var before = held.BoilerVessel.mass;
                Run(held, 1f);
                return (held.HandPumpStop, FireOverlay.HandPumpRow(held)?.Value, held.BoilerVessel.mass > before + 0.01f);
            }
            tenderWater.Value = 0f;
            var dry = Held(toldRig);
            tenderWater.Value = 40000f;
            told.isBrokenReadOut.Value = 1f;
            var broken = Held(toldRig);
            told.isBrokenReadOut.Value = 0f;
            toldRig.HoseIn = true;
            toldRig.HoseOpening = 1f;
            Run(toldRig, 0.1f);
            var hoseStop = toldRig.HandPumpStop;
            var hoseRow = FireOverlay.HandPumpRow(toldRig)?.Value;
            toldRig.HoseIn = false;
            toldRig.HoseOpening = 0f;
            var again = Held(toldRig);
            toldRig.HandPumping = false;
            var steamed = NewBoiler(12f, lever);
            InjectorRig.TryCreate(null, steamed, out _);
            InjectorRig.TryGet(steamed, out var steamedRig);
            steamedRig.HandPumping = true;
            var pressed = Held(steamedRig);
            var pressedLevel = FireOverlay.HandPumpRow(steamedRig)?.Level;
            steamedRig.HandPumping = false;
            Check(notHeldRow == null && pumpingStop == HandPumpStop.None && pumpingRow?.Value == $"{InjectorRig.HandPumpRate:F1} kg/s" && pumpingRow?.Level == null
                  && dry.Stop == HandPumpStop.NoWater && dry.Row == "no water" && !dry.Gained
                  && broken.Stop == HandPumpStop.BoilerBroken && broken.Row == "boiler broken" && !broken.Gained
                  && hoseStop == HandPumpStop.HoseFilling && hoseRow == "hose filling"
                  && again.Stop == HandPumpStop.None && again.Gained
                  && pressed.Stop == HandPumpStop.Pressure && pressed.Row == "over 3 bar" && !pressed.Gained && pressedLevel == AdviceLevel.Watch
                  && HandPump.Notice(pressed.Stop, InjectorRig.HandPumpMaxPressure - 1f) == "The hand pump cannot force water in above 3 bar"
                  && toldRig.OwnTanks,
                $"held, the hand pump's row reads '{pumpingRow?.Value}', and its stop agrees with its step: dry '{dry.Row}', broken '{broken.Row}', " +
                $"a hose in '{hoseRow}', at 11 bar '{pressed.Row}', none of them gaining water; not held, no row; with no car, told to fill its tanks");

            // A Worthington SA beside the injector, matched to an engine exhausting 8 kg/s.
            var fed = NewBoiler(12f, lever);
            InjectorRig.TryCreate(null, fed, out _);
            InjectorRig.TryGet(fed, out var pumpRig);
            var valve = new Port("rfFeedPump", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var exhaust = new Port("steamEngine", new PortDefinition(PortType.READONLY_OUT, PortValueType.MASS_RATE, "EXHAUST_FLOW"), 8f);
            var fullExhaust = new Port("steamEngine", new PortDefinition(PortType.READONLY_OUT, PortValueType.MASS_RATE, "MAX_FLOW"), 15f);
            var chest = new Port("steamEngine", new PortDefinition(PortType.READONLY_OUT, PortValueType.PRESSURE, "STEAM_CHEST_PRESSURE"), 12f);
            pumpRig.AttachPump(new FeedPump(new FeedPumpSpec(FeedHeaterType.Open, 18f), InjectorRig.TenderWaterTemperature),
                "Worthington SA", valve, exhaust, fullExhaust, chest);
            valve.Value = 8f / 18f;
            var pumpMass = pumpRig.BoilerVessel.mass;
            var pumpTaken = Run(pumpRig, 400f) / 4f;
            var pumpAdded = pumpRig.BoilerVessel.mass - pumpMass;
            Check(pumpRig.PumpFlow.State == FeedPumpState.Feeding && pumpAdded > 2000f && pumpRig.PumpFlow.FeedTemperature > 95f && pumpTaken < pumpAdded,
                $"the feed pump fills the boiler with heated water ({pumpAdded:F0} kg in 400 s, now at {pumpRig.PumpFlow.FeedTemperature:F0} C, " +
                $"{pumpTaken:F0} kg from the tender, the rest condensed exhaust; pressure {pumpRig.BoilerVessel.pressure:F1} bar)");
            exhaust.Value = 0f;
            chest.Value = 1f;
            valve.Value = 0.25f;
            Run(pumpRig, 5f);
            Check(pumpRig.PumpFlow.State == FeedPumpState.Choked, "with the throttle shut its drifting valve chokes it to half");
        }

        private static void CheckVrShedHoseParts()
        {
            // A shed hose is a copy of a live station hose, stripped of what
            // the game added as it woke; in VR the plug's control (GizmoVRTK)
            // added its interactable in the game's own DV.CabControls.VRTK, so
            // a copy kept the station's, stale and first, beside its own, and
            // the plug shook in the hand and stayed put (Trainguy611 and
            // SeanJAnimations, 2026-10-19 to 26). Not run: no VR here.
            var added = new[]
            {
                typeof(DV.CabControls.VRTK.GizmoVRTK), typeof(DV.CabControls.VRTK.VRTK_ControlImplBaseInteractableObject),
                typeof(VRTK.GrabAttachMechanics.VRTK_ChildOfControllerGrabAttach),
                typeof(VRTK.SecondaryControllerGrabActions.VRTK_SwapControllerGrabAction), typeof(PluggableObjectKinematicVRFix),
                typeof(DV.CabControls.NonVR.GizmoNonVR),
            };
            var kept = new[] { typeof(PluggableObject), typeof(PropHose), typeof(PlugSocket) };
            Check(added.All(Shed.ShedHoses.IsRuntimePart) && !kept.Any(Shed.ShedHoses.IsRuntimePart),
                "a shed hose's copy loses all the plug's VR grab parts the game adds as it wakes, its interactable too, and keeps the hose" +
                string.Concat(added.Where(t => !Shed.ShedHoses.IsRuntimePart(t)).Select(t => "; kept " + t.Name)
                    .Concat(kept.Where(Shed.ShedHoses.IsRuntimePart).Select(t => "; lost " + t.Name))));
        }

        // The glass on a grade stands by the round barrel's geometry (BoilerTilt), the way the game's own shift goes
        // and near its size, and the fireman takes off just what the boiler's step puts on.
        private static void CheckGlassTilt()
        {
            var def = new BoilerDefinition
            {
                ID = "boiler", diameter = 1.7f, length = 8.8f, capacityMultiplier = 0.85f,
                maxInjectorRate = 20f, waterConsumptionMultiplier = 4f, maxBlowdownRate = 100f,
                safetyValveOpeningPressure = 15f, safetyValveClosingPressure = 14.8f,
                spawnPressure = 14f, spawnWaterLevel = 12000f,
                crownSheetNormalizedWaterLevel = 0.6f, steamOutletNormalizedWaterLevel = 0.98f,
            };
            var boiler = (Boiler)def.InstantiateImplementation();
            var rig = BoilerWaterRig.Create(boiler, null, BoilerWaterRig.Guard.None);
            var step = typeof(Boiler).GetMethod("SimulateWaterLevel", BindingFlags.Instance | BindingFlags.NonPublic);
            (float Stock, float True) Level(float angle)
            {
                boiler.angleExtIn.Value = angle;
                step.Invoke(boiler, new object[] { 0.02f });
                var stock = boiler.waterLevelReadOut.Value;
                rig.AfterWaterLevel(0f);
                return (stock, rig.TrueLevel);
            }
            // 2 % front down (the game's angle is the car's pitch, its euler x), then front up.
            var pitch = (float)(Math.Atan(0.02) * 180.0 / Math.PI);
            var flat = Level(0f);
            var down = Level(pitch);
            var oursDown = BoilerWaterRig.GlassShiftNow(boiler);
            var up = Level(360f - pitch);
            var oursUp = BoilerWaterRig.GlassShiftNow(boiler);
            Check(Math.Abs(flat.True - flat.Stock) < 1e-4f && Math.Abs(down.True - flat.True - oursDown) < 1e-4f && Math.Abs(up.True - flat.True - oursUp) < 1e-4f
                  && oursDown < 0f && oursUp > 0f && Math.Abs(BoilerWaterRig.GlassShift(boiler, flat.True, 0.02f) - oursUp) < 1e-4f,
                $"the fireman takes off the glass's tilt as the boiler has it (2 % front down {oursDown:F3}, front up {oursUp:F3}), on the grade he is on or one ahead");
            Check(Math.Abs(oursUp / (up.Stock - flat.Stock) - 1f) < 0.3f && Math.Abs(oursDown / (down.Stock - flat.Stock) - 1f) < 0.3f,
                $"the round barrel's tilt goes the game's way and is near its size (the game's {down.Stock - flat.Stock:F3} and {up.Stock - flat.Stock:F3})");
            Level(360f - 30f);
            Check(rig.TrueLevel <= 1f, $"on a slope past any railway's the water reads no more than full ({rig.TrueLevel:F2})");
        }

        private static object displayGlassSpan;
        private static MethodInfo displayGlassShow;

        // Supply a learned cab calibration without creating native Unity objects.
        private static bool CalibratedGlassPrefix(float level, ref float __result)
        {
            __result = (float)displayGlassShow.Invoke(displayGlassSpan, new object[] { level });
            return false;
        }

        private static void CheckFiremanGlassDisplay()
        {
            var shown = typeof(FiremanRig).GetProperty("GlassShown");
            var target = typeof(FiremanRig).GetProperty("GlassTargetShown");
            var read = AccessTools.Method(typeof(Visuals.GaugeGlass), "Read", new[] { typeof(TrainCar), typeof(string), typeof(float) });
            Check(shown != null && target != null && read != null,
                "the fireman's displayed glass and target use the shared cab-glass calibration");
            if (shown == null || target == null || read == null)
                return;

            var boiler = (Boiler)new BoilerDefinition
            {
                ID = "boiler", diameter = 1.7f, length = 8.8f,
                crownSheetNormalizedWaterLevel = 0.6f, steamOutletNormalizedWaterLevel = 0.98f,
            }.InstantiateImplementation();
            var rig = (FiremanRig)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(FiremanRig));
            AccessTools.Field(typeof(FiremanRig), "boiler").SetValue(rig, boiler);
            var man = new AutoFireman();
            AccessTools.Field(typeof(FiremanRig), "<CoalFireman>k__BackingField").SetValue(rig, man);
            var injector = (InjectorRig)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(InjectorRig));
            AccessTools.Field(typeof(InjectorRig), "boiler").SetValue(injector, boiler);
            var spanType = typeof(Visuals.GaugeGlass).GetNestedType("Span", BindingFlags.NonPublic);
            displayGlassShow = spanType.GetMethod("Show");
            var harmony = new Harmony("RealisticFiring.AdapterCheck.GlassDisplay");
            var correct = true;
            try
            {
                harmony.Patch(read, prefix: new HarmonyMethod(typeof(Program), nameof(CalibratedGlassPrefix)));
                // JK3 1.0.1's measured glass, LMS 8F, the stock span, and
                // reader modifiers. Compare against the stock indicator itself.
                foreach (var spec in new[] { (0.68f, 0.85f, 1f, 0f, false), (0.70f, 0.95f, 1f, 0f, false),
                    (0.6f, 0.98f, 1f, 0f, false), (0.5f, 0.9f, -2f, 0.5f, true) })
                {
                    var indicator = (IndicatorScaler)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(IndicatorScaler));
                    indicator.minValue = spec.Item1;
                    indicator.maxValue = spec.Item2;
                    var reader = (DV.Simulation.Ports.IndicatorPortReader)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.Simulation.Ports.IndicatorPortReader));
                    reader.valueMultiplier = spec.Item3;
                    reader.valueOffset = spec.Item4;
                    reader.useAbsoluteValue = spec.Item5;
                    displayGlassSpan = Activator.CreateInstance(spanType, new object[] { indicator, reader });
                    float Expected(float raw)
                    {
                        var value = raw * reader.valueMultiplier + reader.valueOffset;
                        AccessTools.Field(typeof(Indicator), "value").SetValue(indicator, reader.useAbsoluteValue ? Math.Abs(value) : value);
                        return indicator.NormalizedValue;
                    }
                    foreach (var raw in new[] { 0.64f, 0.68f, 0.765f, 0.85f, 0.98f })
                    {
                        boiler.waterLevelReadOut.Value = raw;
                        correct &= Math.Abs((float)shown.GetValue(rig) - Expected(raw)) < 1e-5f
                            && Math.Abs(Visuals.GaugeGlass.Read(injector) - Expected(raw)) < 1e-5f;
                    }
                    foreach (var goal in new[] { 0f, 0.3f, 0.55f, 0.75f, 1f, 1.2f })
                    {
                        AccessTools.Field(typeof(AutoFiremanBase), "<GlassTarget>k__BackingField").SetValue(man, goal);
                        correct &= Math.Abs((float)target.GetValue(rig) - Expected(0.6f + goal * 0.38f)) < 1e-5f
                            && man.GlassTarget == goal;
                    }
                }
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                displayGlassSpan = null;
                displayGlassShow = null;
            }
            Check(correct, "fireman levels and holding targets match the cab/F6 calibration, including JK3, modifiers, and out-of-range targets");
            bool Calls(string name, MethodInfo getter)
            {
                var method = AccessTools.Method(typeof(FiremanPanel), name);
                var iterator = method.GetCustomAttribute<System.Runtime.CompilerServices.IteratorStateMachineAttribute>();
                if (iterator != null)
                    method = AccessTools.Method(iterator.StateMachineType, "MoveNext");
                return PatchProcessor.GetOriginalInstructions(method).Any(i => Equals(i.operand, getter));
            }
            Check(Calls("Read", shown.GetGetMethod()) && Calls("ReadRows", shown.GetGetMethod())
                  && Calls("ReadRows", target.GetGetMethod()) && Calls("Describe", shown.GetGetMethod()) && Calls("Describe", target.GetGetMethod()),
                "the compact fireman HUD, tablet/shared card, detailed rows and descriptions use calibrated glass readings");
        }

        private static void CheckOverlayBoilerFallback()
        {
            var boiler = (Boiler)new BoilerDefinition
            {
                ID = "boiler", diameter = 1.7f, length = 8.8f,
                spawnPressure = 12f, spawnWaterLevel = 12000f,
                safetyValveOpeningPressure = 15f, safetyValveClosingPressure = 14.8f,
                crownSheetNormalizedWaterLevel = 0.6f, steamOutletNormalizedWaterLevel = 0.98f,
            }.InstantiateImplementation();
            var water = BoilerWaterRig.Create(boiler, null, BoilerWaterRig.Guard.None);
            var injector = (InjectorRig)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(InjectorRig));
            AccessTools.Field(typeof(InjectorRig), "boiler").SetValue(injector, boiler);
            var vessel = (WaterPressureVessel)AccessTools.Field(typeof(Boiler), "vessel").GetValue(boiler);
            var gauges = AccessTools.Method(typeof(FireOverlay), "WaterGauges");
            FireOverlay.Card Read(InjectorRig optional)
            {
                var card = new FireOverlay.Card();
                gauges.Invoke(null, new object[] { card, optional, water });
                return card;
            }
            var spanType = typeof(Visuals.GaugeGlass).GetNestedType("Span", BindingFlags.NonPublic);
            displayGlassShow = spanType.GetMethod("Show");
            var indicator = (IndicatorScaler)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(IndicatorScaler));
            indicator.minValue = 0.68f;
            indicator.maxValue = 0.85f;
            var reader = (DV.Simulation.Ports.IndicatorPortReader)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.Simulation.Ports.IndicatorPortReader));
            reader.valueMultiplier = 1f;
            displayGlassSpan = Activator.CreateInstance(spanType, new object[] { indicator, reader });
            var readGlass = AccessTools.Method(typeof(Visuals.GaugeGlass), "Read", new[] { typeof(TrainCar), typeof(string), typeof(float) });
            var harmony = new Harmony("RealisticFiring.AdapterCheck.OverlayBoilerFallback");
            try
            {
                harmony.Patch(readGlass, prefix: new HarmonyMethod(typeof(Program), nameof(CalibratedGlassPrefix)));
                boiler.waterLevelReadOut.Value = 0.765f;
                vessel.pressure = 12f;
                vessel.waterTemp = 180f;
                var off = Read(null);
                var on = Read(injector);
                Check(water.WaterLevelPortId == "boiler.WATER_LEVEL_NORMALIZED"
                      && Math.Abs(off.Gauges[2].Value - 0.5f) < 1e-5f
                      && off.Gauges[2].Text == "50%" && off.Gauges[3].Text == "11.0 bar"
                      && Math.Abs(off.Gauges[3].Value - 11f / 14f / 1.1f) < 1e-5f,
                    "without realistic injectors the shared overlay/tablet gauges read the boiler and calibrated JK3 glass");
                Check(on.Gauges[2].Value == off.Gauges[2].Value && on.Gauges[3].Value == off.Gauges[3].Value
                      && on.Gauges[3].Text == off.Gauges[3].Text && on.Gauges[3].Level == off.Gauges[3].Level,
                    "enabling realistic injectors keeps the same boiler gauge pressure and working band");
                vessel.pressure = 1f;
                vessel.waterTemp = 40f;
                off = Read(null);
                on = Read(injector);
                Check(off.Gauges[3].Text == "water 40 °C" && off.Gauges[3].Value == 0f
                      && on.Gauges[3].Text == off.Gauges[3].Text,
                    "a cold boiler shows its water temperature with realistic injectors off or on");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                displayGlassSpan = null;
                displayGlassShow = null;
            }
        }

        // The boiler water rig on a stock boiler with the S282's crown sheet,
        // its hooks run between the stock steps in tick order as the patches do
        // (the stock damage step needs Unity's curves, so its crown sheet test
        // is read instead).
        private static bool BlockClockSkip() => false;

        private static void CheckBoilerWater()
        {
            var failuresOn = new SimGameParams(true, false, false, 1f, 1f);
            var injector = new Port("injector", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var blowdown = new Port("blowdown", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var tenderWater = new Port("tender", new PortDefinition(PortType.READONLY_OUT, PortValueType.WATER, "AMOUNT"), 40000f);
            var consumed = new Port("tender", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.WATER, "CONSUME_EXT_IN"));
            var heat = new Port("firebox", new PortDefinition(PortType.READONLY_OUT, PortValueType.HEAT_RATE, "HEAT"));
            var fireTemperature = new Port("firebox", new PortDefinition(PortType.READONLY_OUT, PortValueType.TEMPERATURE, "TEMPERATURE"), 1000f);
            var steamDraw = new Port("steam", new PortDefinition(PortType.READONLY_OUT, PortValueType.MASS_RATE, "CONSUMPTION"));

            Boiler NewBoiler(float waterVolume, float spawn = 14f)
            {
                var def = new BoilerDefinition
                {
                    ID = "boiler",
                    diameter = 1.7f,
                    length = 8.8f,
                    capacityMultiplier = 0.85f,
                    maxInjectorRate = 20f,
                    waterConsumptionMultiplier = 4f,
                    maxBlowdownRate = 100f,
                    safetyValveOpeningPressure = 15f,
                    safetyValveClosingPressure = 14.8f,
                    spawnPressure = spawn,
                    spawnWaterLevel = waterVolume,
                    crownSheetNormalizedWaterLevel = 0.6f,
                    crownSheetTempSmoothTime = 60f,
                    crownSheetOverheatTemp = 600f,
                    minimumExplosionPressure = 5f,
                    steamOutletNormalizedWaterLevel = 0.98f,
                };
                var boiler = (Boiler)def.InstantiateImplementation();
                boiler.SetGameParams(failuresOn);
                void Connect(string name, Port port) => boiler.GetAllPortReferences().Single(r => r.id == "boiler." + name).SetPortReference(port);
                Connect("INJECTOR", injector);
                Connect("BLOWDOWN", blowdown);
                Connect("WATER", tenderWater);
                Connect("WATER_CONSUMPTION", consumed);
                Connect("HEAT", heat);
                Connect("FIREBOX_TEMPERATURE", fireTemperature);
                Connect("STEAM_CONSUMPTION", steamDraw);
                return boiler;
            }

            void Call(Boiler boiler, string step, float dt) =>
                typeof(Boiler).GetMethod(step, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(boiler, new object[] { dt });

            void Run(Boiler boiler, BoilerWaterRig rig, float seconds)
            {
                const float dt = 0.02f;
                for (var t = 0f; t < seconds; t += dt)
                {
                    rig.BeginTick(dt);
                    Call(boiler, "SimulateInjector", dt);
                    rig.AfterFeed();
                    Call(boiler, "SimulateSteamConsumption", dt);
                    Call(boiler, "SimulateSafetyValve", dt);
                    var before = rig.MassNow;
                    Call(boiler, "SimulateBlowdown", dt);
                    rig.AfterBlowdown(before);
                    Call(boiler, "SimulateEvaporation", dt);
                    Call(boiler, "SimulateWaterLevel", dt);
                    rig.AfterWaterLevel(dt);
                    rig.SimulateCrownSheet(dt);
                }
            }

            RealisticFiring.Main.Settings.BoilerWaterQuality = FeedWaterQuality.Average;

            // Hold the S282 vessel at working pressure. Exercise the heat port,
            // steam tables and scale setting without draining the boiler.
            var working = NewBoiler(12000f);
            var workingRig = BoilerWaterRig.Create(working, null, BoilerWaterRig.Guard.None);
            heat.Value = 4e6f;
            workingRig.AfterWaterLevel(1f);
            var firstScale = workingRig.Fouling.ScaleMass;
            for (var second = 1; second < 6 * 3600; second++)
                workingRig.AfterWaterLevel(1f);
            var scale = workingRig.Fouling.ScaleMass;
            RealisticFiring.Main.Settings.BoilerWaterImpurities = false;
            workingRig.AfterWaterLevel(1f);
            RealisticFiring.Main.Settings.BoilerWaterImpurities = true;
            heat.Value = 0f;
            Check(firstScale > 0.006f && firstScale < 0.008f && workingRig.Fouling.ScaleMass == scale
                  && workingRig.FoulingLoss > 0.012f && workingRig.FoulingLoss < 0.015f,
                $"six hours at 4 MW on average water costs {workingRig.FoulingLoss:P2} in scale ({scale:F1} kg), "
                + $"starting at {firstScale:F4} kg/s and stopping with impurities off");

            // The feed brings solids at the setting's concentration; the blowdown takes them out.
            var fed = NewBoiler(12000f);
            var fedRig = BoilerWaterRig.Create(fed, null, BoilerWaterRig.Guard.None);
            var massBefore = fedRig.MassNow;
            var solidsBefore = fedRig.Water.Solids + fedRig.Water.SuspendedSludge;
            injector.Value = 0.5f;
            Run(fed, fedRig, 10f);
            injector.Value = 0f;
            var added = fedRig.MassNow - massBefore;
            var brought = fedRig.Water.Solids + fedRig.Water.SuspendedSludge + fedRig.Water.SettledSludge - solidsBefore;
            var expected = added * fedRig.Water.FeedConcentration * 1e-6f;
            Check(added > 50f && Math.Abs(brought - expected) < 0.1f * expected,
                $"the feed brings its solids ({added:F0} kg fed, {brought * 1000f:F1} g of solids, {expected * 1000f:F1} g expected)");
            blowdown.Value = 1f;
            var beforeBlow = fedRig.MassNow;
            Run(fed, fedRig, 3f);
            blowdown.Value = 0f;
            Check(beforeBlow - fedRig.MassNow > 200f && fedRig.Water.BlownOut > 0f,
                $"a 3-second blowdown takes the water and its solids ({beforeBlow - fedRig.MassNow:F0} kg, {fedRig.Water.BlownOut * 1000f:F1} g of solids)");

            // Water past foaming shows in the glass and carries water over.
            var foamy = NewBoiler(12000f);
            var foamyRig = BoilerWaterRig.Create(foamy, null, BoilerWaterRig.Guard.None);
            foamyRig.Water.Restore(foamyRig.MassNow * 6000e-6f, 0f, 0f, foamyRig.MassNow);
            Run(foamy, foamyRig, 20f);
            var rise = 0f;
            for (var i = 0; i < 50; i++)
            {
                Run(foamy, foamyRig, 0.1f);
                rise = Math.Max(rise, foamyRig.GlassLevel - foamyRig.TrueLevel);
            }
            var quality = foamy.outletSteamQualityReadOut.Value;
            Check(foamyRig.Water.Foam > 0.1f && rise > 0.01f && quality < 0.99f,
                $"foaming water lifts the glass and wets the steam (foam {foamyRig.Water.Foam:F2}, glass up to {rise:F3} high, steam quality {quality:F3})");

            // A bared crown sheet: the plug melts and saves the sheet; without one it fails.
            var plugged = NewBoiler(8000f);
            var plugRig = BoilerWaterRig.Create(plugged, null, BoilerWaterRig.Guard.FusiblePlug);
            var bare = NewBoiler(8000f);
            var bareRig = BoilerWaterRig.Create(bare, null, BoilerWaterRig.Guard.None);
            // A new boiler's crown sheet starts at 0 C: let it reach the water's
            // temperature under a dead fire before the fire heats the bared sheet.
            fireTemperature.Value = 0f;
            Run(plugged, plugRig, 600f);
            Run(bare, bareRig, 600f);
            fireTemperature.Value = 1000f;

            var pressureBefore = plugRig.BoilerPressure;
            var meltTime = 0f;
            while (!plugRig.Plug.Melted && meltTime < 60f)
            {
                Run(plugged, plugRig, 0.5f);
                meltTime += 0.5f;
            }
            Run(plugged, plugRig, 120f);
            Run(bare, bareRig, 120f + meltTime);
            Check(plugRig.Plug.Melted && meltTime < 15f && !plugRig.CrownSheetWouldFail && plugRig.PlugVent > 0f && plugRig.BoilerPressure < pressureBefore,
                $"bared, the plug melts in {meltTime:F1} s and blows into the firebox ({plugRig.PlugVent:F2} kg/s, {pressureBefore:F1} -> {plugRig.BoilerPressure:F1} bar), " +
                $"holding the crown sheet at {plugRig.CrownSheetTemperatureNow:F0} C");
            Check(bareRig.CrownSheetWouldFail, $"without a plug the stock crown sheet fails ({bareRig.CrownSheetTemperatureNow:F0} C at {bareRig.BoilerPressure:F1} bar)");

            var alarmed = NewBoiler(8000f);
            var alarmRig = BoilerWaterRig.Create(alarmed, null, BoilerWaterRig.Guard.LowWaterAlarm);
            Run(alarmed, alarmRig, 1f);
            var quiet = NewBoiler(12000f);
            var quietRig = BoilerWaterRig.Create(quiet, null, BoilerWaterRig.Guard.LowWaterAlarm);
            Run(quiet, quietRig, 1f);
            Check(alarmRig.Alarm.Sounding && !quietRig.Alarm.Sounding,
                $"the alarm blows at {alarmRig.TrueLevel:F2} of the boiler and not at {quietRig.TrueLevel:F2} (crown sheet at 0.60)");

            // A washout renews the plug and water but leaves soot and half the scale.
            var data = plugged.GetSaveStateData();
            plugRig.Save(data);
            var loaded = NewBoiler(8000f);
            var loadedRig = BoilerWaterRig.Create(loaded, null, BoilerWaterRig.Guard.FusiblePlug);
            loaded.SetSaveStateData(data);
            BoilerWaterRig.OnLoaded(loaded, data);
            Check(loadedRig.Plug.Melted && Math.Abs(loadedRig.Water.Solids - plugRig.Water.Solids) < 1e-4f,
                "the water and the melted plug save and load with the boiler");
            loadedRig.Fouling.Restore(4f, 0.1f);
            loadedRig.Washout();
            Check(!loadedRig.Plug.Melted && loadedRig.Water.SettledSludge == 0f && loadedRig.PlugVent == 0f,
                "a washout renews the plug and freshens the water");
            Check(loadedRig.Fouling.ScaleMass == 2f && loadedRig.Fouling.SootLoss == 0.1f,
                "a washout removes half the scale and leaves tube soot alone");

            void DirtyBoiler(BoilerWaterRig rig)
            {
                rig.Fouling.Restore(4f, 0.1f);
                rig.Water.Restore(5f, 2f, 1f, rig.MassNow);
            }

            bool StillDirty(BoilerWaterRig rig) =>
                Math.Abs(rig.Fouling.ScaleMass - 4f) < 0.001f && rig.Fouling.SootLoss == 0.1f
                && Math.Abs(rig.Water.Solids - 5f) < 0.001f && Math.Abs(rig.Water.SettledSludge - 2f) < 0.001f
                && Math.Abs(rig.Water.SuspendedSludge - 1f) < 0.001f;

            bool FreshWater(BoilerWaterRig rig)
            {
                // Fresh feed brings its own suspended minerals, even after all the old sludge is gone.
                var freshSludge = rig.MassNow * rig.Water.FeedConcentration * 1e-6f * BoilerWater.SludgeShare;
                return rig.Water.SettledSludge == 0f && Math.Abs(rig.Water.SuspendedSludge - freshSludge) < 1e-5f
                    && Math.Abs(rig.Water.FoamingConcentration - rig.Water.FeedConcentration) < 0.01f;
            }

            // A pit stop's repair renews a melted plug, as the game renews a
            // burst boiler; the damage loading, a repair short of 95 %, and a
            // repair with the plug whole do not.
            var repairedBoiler = NewBoiler(8000f);
            var repairRig = BoilerWaterRig.Create(repairedBoiler, null, BoilerWaterRig.Guard.FusiblePlug);
            repairRig.MeltPlug();
            blowdown.Value = 1f;
            Run(repairedBoiler, repairRig, 5f);
            blowdown.Value = 0f;
            repairRig.NoteHealth(0.4f, 1f);
            repairRig.NoteHealth(1f, 1f);
            var meltedAtLoad = repairRig.Plug.Melted;
            for (var i = 0; i < 60; i++)
                repairRig.NoteHealth(0.5f, 0.5f);
            repairRig.NoteHealth(0.9f, 0.5f);
            var meltedShort = repairRig.Plug.Melted;
            DirtyBoiler(repairRig);
            var drained = repairRig.MassNow;
            repairRig.NoteHealth(0.9f, 1f);
            Run(repairedBoiler, repairRig, 0.02f);
            Check(meltedAtLoad && meltedShort && !repairRig.Plug.Melted && repairRig.PlugVent == 0f && repairRig.MassNow > drained,
                $"a repair of the engine renews a melted plug and refills the boiler ({drained:F0} -> {repairRig.MassNow:F0} kg); the damage loading and a repair short of 95 % do not");
            Check(StillDirty(repairRig), "replacing a melted plug during manual repair leaves the boiler dirty");
            repairRig.Washout();
            Check(FreshWater(repairRig) && Math.Abs(repairRig.Fouling.ScaleMass - 2f) < 0.001f && repairRig.Fouling.SootLoss == 0.1f,
                "a washout after manual repair clears accumulated sludge, halves scale and leaves tube soot alone");
            var whole = NewBoiler(8000f);
            var wholeRig = BoilerWaterRig.Create(whole, null, BoilerWaterRig.Guard.FusiblePlug);
            for (var i = 0; i < 60; i++)
                wholeRig.NoteHealth(0.5f, 1f);
            var wholeMass = wholeRig.MassNow;
            wholeRig.NoteHealth(1f, 1f);
            Check(!wholeRig.Plug.Melted && wholeRig.MassNow == wholeMass, "a repair with the plug whole leaves the boiler as it is");

            // A cold boiler's water is at the air's temperature, not boiling:
            // a fire heats it at the atmosphere's pressure until it boils,
            // where the game's cold boiler raised pressure at once; and the
            // water's temperature saves and loads.
            injector.Value = 0f;
            blowdown.Value = 0f;
            steamDraw.Value = 0f;
            var cold = NewBoiler(8000f, 1f);
            var coldRig = BoilerWaterRig.Create(cold, null, BoilerWaterRig.Guard.None);
            var startTemp = coldRig.WaterTemperature;
            var stock = NewBoiler(8000f, 1f);
            Run(cold, coldRig, 0.02f);
            Call(stock, "SimulateWaterLevel", 0.02f);
            var coldLevel = coldRig.TrueLevel;
            var stockLevel = stock.waterLevelReadOut.Value;
            heat.Value = 20e6f;
            Run(cold, coldRig, 60f);
            for (var t = 0f; t < 60f; t += 0.02f)
                Call(stock, "SimulateEvaporation", 0.02f);
            var warmTemp = coldRig.WaterTemperature;
            var warmPressure = coldRig.BoilerPressure;
            var stockPressure = stock.pressureReadOut.Value;
            var saved = cold.GetSaveStateData();
            coldRig.Save(saved);
            var reloaded = NewBoiler(8000f, 1f);
            var reloadedRig = BoilerWaterRig.Create(reloaded, null, BoilerWaterRig.Guard.None);
            reloaded.SetSaveStateData(saved);
            var stockLoadTemp = reloadedRig.WaterTemperature;
            BoilerWaterRig.OnLoaded(reloaded, saved);
            var loadedTemp = reloadedRig.WaterTemperature;
            var boiledAt = 0f;
            for (var t = 60f; t < 400f && boiledAt == 0f; t += 1f)
            {
                Run(cold, coldRig, 1f);
                if (coldRig.BoilerPressure > 1.05f)
                    boiledAt = t + 1f;
            }
            heat.Value = 0f;
            Check(coldLevel < stockLevel - 0.015f,
                $"cold water stands lower in the glass than boiling: {coldLevel:F3} of the boiler at 25 C, the game's {stockLevel:F3}");
            Check(Math.Abs(startTemp - BoilerWaterRig.AmbientWater) < 1f && warmPressure <= 1.01f && warmTemp > 50f && warmTemp < 70f
                  && stockPressure > 1.5f && boiledAt > 100f && Math.Abs(loadedTemp - warmTemp) < 0.5f && stockLoadTemp > 99f,
                $"a cold boiler starts at {startTemp:F0} C and after 60 s of a 20 MW fire is {warmTemp:F0} C at {warmPressure - 1f:F2} bar on the gauge " +
                $"(the game's cold boiler {stockPressure - 1f:F1} bar), boiling after {boiledAt:F0} s; saved and loaded at {loadedTemp:F0} C (the stock load {stockLoadTemp:F0} C)");

            var started = NewBoiler(8000f, 1f);
            var startedRig = BoilerWaterRig.Create(started, null, BoilerWaterRig.Guard.None);
            Run(started, startedRig, 0.02f);
            var steelBefore = startedRig.Steel.Temperature;
            started.waterChangeRequestedExtIn.ExternalValueUpdate(3f);
            startedRig.Washout();
            var startedAt = startedRig.BoilerPressure;
            Run(started, startedRig, 60f);
            Check(steelBefore < 30f && startedAt > 12.5f && startedRig.BoilerPressure > startedAt - 0.3f
                  && Math.Abs(startedRig.Steel.Temperature - startedRig.WaterTemperature) < 2f,
                $"a cold engine started up holds its {startedAt - 1f:F1} bar: {startedRig.BoilerPressure - 1f:F1} bar a minute on, " +
                $"its steel {startedRig.Steel.Temperature:F0} C (was {steelBefore:F0}) with its water at {startedRig.WaterTemperature:F0} C");

            // The steel gives its heat back as the pressure falls: drawing
            // 5 kg/s for a minute with no fire, the pressure falls less than
            // in the game's boiler of water alone. And the falling pressure
            // flashes steam in the water: the glass stands above the water,
            // and settles back once the pressure rises again.
            void RunStock(Boiler boiler, float seconds)
            {
                const float dt = 0.02f;
                for (var t = 0f; t < seconds; t += dt)
                {
                    Call(boiler, "SimulateSteamConsumption", dt);
                    Call(boiler, "SimulateSafetyValve", dt);
                    Call(boiler, "SimulateEvaporation", dt);
                    Call(boiler, "SimulateWaterLevel", dt);
                }
            }
            var steeled = NewBoiler(8000f);
            var steeledRig = BoilerWaterRig.Create(steeled, null, BoilerWaterRig.Guard.None);
            var waterOnly = NewBoiler(8000f);
            Run(steeled, steeledRig, 1f);
            RunStock(waterOnly, 1f);
            var steeledStart = steeledRig.BoilerPressure;
            var bareStart = waterOnly.pressureReadOut.Value;
            steamDraw.Value = 5f;
            Run(steeled, steeledRig, 30f);
            var flashing = steeled.waterLevelReadOut.Value - steeledRig.TrueLevel;
            Run(steeled, steeledRig, 30f);
            RunStock(waterOnly, 60f);
            steamDraw.Value = 0f;
            var steeledDrop = steeledStart - steeledRig.BoilerPressure;
            var bareDrop = bareStart - waterOnly.pressureReadOut.Value;
            heat.Value = 20e6f;
            Run(steeled, steeledRig, 30f);
            heat.Value = 0f;
            var settled = steeled.waterLevelReadOut.Value - steeledRig.TrueLevel;
            // Soot keeps heat from the water even after a manual repair.
            var clean = NewBoiler(8000f, 1f);
            var cleanRig = BoilerWaterRig.Create(clean, null, BoilerWaterRig.Guard.None);
            var fouled = NewBoiler(8000f, 1f);
            var fouledRig = BoilerWaterRig.Create(fouled, null, BoilerWaterRig.Guard.None);
            fouledRig.Fouling.Restore(0f, 0.1f);
            heat.Value = 20e6f;
            Run(clean, cleanRig, 60f);
            Run(fouled, fouledRig, 60f);
            heat.Value = 0f;
            var cleanRise = cleanRig.WaterTemperature - BoilerWaterRig.AmbientWater;
            var fouledRise = fouledRig.WaterTemperature - BoilerWaterRig.AmbientWater;
            Check(fouledRise < 0.93f * cleanRise,
                $"tubes sooted 10 % warm a cold boiler {fouledRise:F1} K in a minute against {cleanRise:F1} K clean");

            DirtyBoiler(fouledRig);
            var beforeRepair = new JObject();
            fouledRig.Save(beforeRepair);
            beforeRepair["rfFoulingWear"] = 0.2f;
            fouledRig.Load(beforeRepair);
            for (var i = 0; i < 60; i++)
                fouledRig.NoteHealth(1f, 0.8f);
            fouledRig.NoteHealth(1f, 0.9f);
            var partialRepair = new JObject();
            fouledRig.Save(partialRepair);
            Check(StillDirty(fouledRig) && Math.Abs(partialRepair.Value<float>("rfFoulingWear") - 0.1f) < 1e-5f
                  && Math.Abs(partialRepair.Value<float>("rfPaidFoulingWear") - 0.1f) < 1e-5f,
                "a partial manual repair pays half the fouling wear and leaves the boiler dirty");

            var resumed = BoilerWaterRig.Create(NewBoiler(8000f, 1f), null, BoilerWaterRig.Guard.None);
            resumed.Load(partialRepair);
            for (var i = 0; i < 60; i++)
                resumed.NoteHealth(1f, 0.9f);
            resumed.NoteHealth(1f, 1f);
            var fullRepair = new JObject();
            resumed.Save(fullRepair);
            Check(StillDirty(resumed) && fullRepair.Value<float>("rfFoulingWear") == 0f
                  && Math.Abs(fullRepair.Value<float>("rfPaidFoulingWear") - 0.2f) < 1e-5f,
                "after reloading, a full manual repair pays the remaining wear and leaves the boiler dirty");
            resumed.AutomaticService();
            var serviced = new JObject();
            resumed.Save(serviced);
            Check(resumed.Fouling.ScaleMass == 0f && resumed.Fouling.SootLoss == 0f && FreshWater(resumed)
                  && serviced.Value<float>("rfFoulingWear") == 0f && serviced.Value<float>("rfPaidFoulingWear") == 0f,
                "automatic service cleans the tubes and boiler, freshens the water and clears the fouling wear");
            Check(steeledDrop < 0.95f * bareDrop && flashing > 0.01f && settled < 0.002f,
                $"drawing 5 kg/s for a minute with no fire the pressure falls {steeledDrop:F2} bar with the steel, {bareDrop:F2} with water alone; " +
                $"falling, the glass stands {flashing:F3} of the boiler above the water, rising again {settled:F3}");

            // A hot boiler blown down dry and filled from the shed's hot-water
            // hose doesn't burst: the steel gives the first water in no more
            // heat than it can take (Progamer0totally and Enchestor, 2026-10-26:
            // an S282 with no fire or pressure blew up as the hot water went in).
            var vesselField = typeof(Boiler).GetField("vessel", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var opening in new[] { 1f, 0.1f })
            {
                var washed2 = NewBoiler(12000f, 13f);
                var washedRig2 = BoilerWaterRig.Create(washed2, null, BoilerWaterRig.Guard.None);
                fireTemperature.Value = 190f;
                heat.Value = 0f;
                var peakPressure = 0f;
                var peakCrown = 0f;
                var peakWater = 0f;
                var lowWater = float.MaxValue;
                var burst = false;
                void Watch()
                {
                    peakPressure = Math.Max(peakPressure, washedRig2.BoilerPressure);
                    peakCrown = Math.Max(peakCrown, washedRig2.CrownSheetTemperatureNow);
                    if (washedRig2.MassNow > 0f)
                    {
                        peakWater = Math.Max(peakWater, washedRig2.WaterTemperature);
                        lowWater = Math.Min(lowWater, washedRig2.WaterTemperature);
                    }
                    burst |= washedRig2.CrownSheetWouldFail || washedRig2.BoilerPressure > 15f * 1.5f
                        || float.IsNaN(washedRig2.BoilerPressure) || float.IsInfinity(washedRig2.BoilerPressure);
                }
                blowdown.Value = 1f;
                for (var t = 0f; t < 600f && washedRig2.MassNow > 0f; t += 1f)
                {
                    Run(washed2, washedRig2, 1f);
                    Watch();
                }
                blowdown.Value = 0f;
                var drainedDry = washedRig2.MassNow <= 0f;
                var steelWhenDry = washedRig2.Steel.Temperature;
                for (var t = 0f; t < 60f; t += 0.02f)
                {
                    const float dt = 0.02f;
                    washedRig2.BeginTick(dt);
                    var vessel = (WaterPressureVessel)vesselField.GetValue(washed2);
                    vessel.AddWater(InjectorRig.HoseRate * opening * dt, InjectorRig.HotWaterTemperature);
                    washedRig2.AfterFeed();
                    Call(washed2, "SimulateSteamConsumption", dt);
                    Call(washed2, "SimulateSafetyValve", dt);
                    Call(washed2, "SimulateEvaporation", dt);
                    Call(washed2, "SimulateWaterLevel", dt);
                    washedRig2.AfterWaterLevel(dt);
                    washedRig2.SimulateCrownSheet(dt);
                    Watch();
                }
                fireTemperature.Value = 1000f;
                Check(drainedDry && !burst && peakWater < 250f && lowWater > 0f,
                    $"a hot boiler blown dry (steel {steelWhenDry:F0} C) and filled from the shed's hot-water hose {opening:P0} open for a minute doesn't burst: " +
                    $"water {lowWater:F0} to {peakWater:F0} C, crown sheet up to {peakCrown:F0} C, pressure up to {peakPressure:F1} bar" +
                    (drainedDry ? "" : $" (not drained: {washedRig2.MassNow:F0} kg left)"));
            }

            // Exercise the hose pressure interlock, not direct AddWater:
            // after a drained, unheated boiler cools, the real hose must
            // reach its fill stop without needing blowdown or a restart.
            foreach (var hotWater in new[] { false, true })
            {
                var filling = NewBoiler(12000f, 13f);
                var waterRig = BoilerWaterRig.Create(filling, null, BoilerWaterRig.Guard.None);
                var vessel = (WaterPressureVessel)vesselField.GetValue(filling);
                vessel.RemoveWater(vessel.mass);
                vessel.Update();
                Call(filling, "SimulateWaterLevel", 0.1f);
                waterRig.Steel.Settle(192f);
                heat.Value = 0f;
                fireTemperature.Value = 25f;
                blowdown.Value = injector.Value = steamDraw.Value = 0f;
                waterRig.CoolEmpty(8f * 3600f);
                var cooled = waterRig.Steel.Temperature;
                InjectorRig.TryCreate(null, filling, out _);
                InjectorRig.TryGet(filling, out var hose);
                hose.HoseIn = true;
                hose.HoseOpening = 0.5f;
                hose.HoseHot = hotWater;
                var mostPressure = 0f;
                for (var i = 0; i < 24000 && filling.waterLevelReadOut.Value < InjectorRig.HoseFillLevel; i++)
                {
                    const float dt = 0.1f;
                    waterRig.BeginTick(dt);
                    hose.Simulate(dt);
                    waterRig.AfterFeed();
                    Call(filling, "SimulateSteamConsumption", dt);
                    Call(filling, "SimulateEvaporation", dt);
                    Call(filling, "SimulateWaterLevel", dt);
                    waterRig.AfterWaterLevel(dt);
                    mostPressure = Math.Max(mostPressure, vessel.pressure);
                }
                hose.Simulate(0.1f);
                Check(cooled < 50f && filling.waterLevelReadOut.Value >= InjectorRig.HoseFillLevel
                      && !hose.HoseFilling && mostPressure <= InjectorRig.HoseMaxPressure,
                    $"a hot drained boiler cools to {cooled:F1} C and the actual {(hotWater ? "hot" : "cold")} hose at half opening reaches its fill stop " +
                    $"({filling.waterLevelReadOut.Value:P1}, peak {mostPressure:F2} bar absolute) without blowdown");
            }
            // Multiplayer can veto a clock skip. Exercise Harmony's real
            // skip-original path: our postfix must not cool anything then.
            var blocked = NewBoiler(12000f, 13f);
            var blockedRig = BoilerWaterRig.Create(blocked, null, BoilerWaterRig.Guard.None);
            var blockedVessel = (WaterPressureVessel)vesselField.GetValue(blocked);
            blockedVessel.RemoveWater(blockedVessel.mass);
            blockedVessel.Update();
            heat.Value = 0f;
            blockedRig.Steel.Settle(192f);
            var clockPatch = new Harmony("RealisticFiring.AdapterCheck.BlockedClockSkip");
            try
            {
                clockPatch.CreateClassProcessor(typeof(EmptyBoilerTimeAdvancePatch)).Patch();
                clockPatch.Patch(AccessTools.Method(typeof(DV.TimeAdvance), nameof(DV.TimeAdvance.AdvanceTime)),
                    prefix: new HarmonyMethod(typeof(Program), nameof(BlockClockSkip)) { priority = Priority.First });
                DV.TimeAdvance.AdvanceTime(8f * 3600f, true);
                Check(blockedRig.Steel.Temperature == 192f,
                    "a clock skip vetoed by another Harmony prefix does not cool a drained boiler");
            }
            finally
            {
                clockPatch.UnpatchAll(clockPatch.Id);
            }
            fireTemperature.Value = 1000f;
        }

        // An oil burner: the oil firebox has the stock firebox's contract, the
        // oil feed CCL's stoker's; lit waste and oil with the atomizer light the
        // fire, the tender pays at the stoker's multiplier, and the burner's
        // steam comes from the boiler.
        private static void CheckOilBurner(SimGameParams gameParams)
        {
            var fireboxDef = new FireboxDefinition { ID = Id, maxCoalCapacity = 200f, burnTime = 100f, efficiencyAtMaxCombustion = 0.6f, startupMaxPressure = 22f };
            var stock = new Firebox(fireboxDef);
            var oil = new RealisticOilFirebox(fireboxDef, null);

            // Oil pooled in the pan and its vapor survive a save, and old
            // saves keep the pooled oil they wrote under the stock coal key
            // (audit 2026-10-10: both came back zero).
            var pooled = new RealisticOilFirebox(fireboxDef, null);
            var hazard = pooled.Model.Snapshot();
            hazard.PooledOil = 3f;
            hazard.Vapor = 1f;
            pooled.Model.Mirror(hazard);
            var oilSave = pooled.GetSaveStateData();
            var reloaded = new RealisticOilFirebox(fireboxDef, null);
            reloaded.SetSaveStateData(oilSave);
            var oldSave = new RealisticOilFirebox(fireboxDef, null);
            oldSave.SetSaveStateData(new JObject { ["coalMass"] = 2f });
            Check(reloaded.Model.PooledOil == 3f && reloaded.Model.Vapor == 1f && oldSave.Model.PooledOil == 2f && oldSave.Model.Vapor == 0f,
                $"pooled oil and vapor survive a save ({reloaded.Model.PooledOil:F0} and {reloaded.Model.Vapor:F0} kg), and an old save keeps its pooled oil");
            oil.SetGameParams(gameParams);
            Check(Describe(stock) == Describe(oil) && stock.id == oil.id && oil.HasSaveData,
                $"the oil firebox keeps the stock firebox's ID, ports, and references ({oil.GetAllPorts().Count} ports, {oil.GetAllPortReferences().Count} references)" +
                Difference(Describe(stock), Describe(oil)));

            var dv = Environment.GetEnvironmentVariable("DV_INSTALL_DIR")
                     ?? Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "", ".local/share/Steam/steamapps/common/Derail Valley");
            var importer = Path.Combine(dv, "Mods", "DVCustomCarLoader", "CCL.Importer.dll");
            if (!File.Exists(importer))
            {
                Console.WriteLine("skip oil feed checks: Custom Car Loader is not installed");
                return;
            }
            var cclDefType = Assembly.LoadFrom(importer).GetType(OilBurnerFit.StokerTypeName);
            var cclDef = (SimComponentDefinition)Activator.CreateInstance(cclDefType);
            cclDef.ID = "autostoker";
            var ccl = cclDef.InstantiateImplementation();
            var feed = new OilFeed(StokerDefinitionPatch.Read(cclDef), null, 0.5f, steamWired: false);
            feed.SetGameParams(gameParams);
            Check(Describe(ccl) == Describe(feed) && ccl.id == feed.id,
                $"the oil feed keeps CCL's stoker's ID, ports, and references ({feed.GetAllPorts().Count} ports, {feed.GetAllPortReferences().Count} references)");

            // Oil a time skip burned: gone at once from a container, so a save made before the next tick has it gone,
            // and with the next draw through a port passed on, which is only read as it ticks.
            OilFeed Drawing(Port amount, Port consumption)
            {
                var drawing = new OilFeed(StokerDefinitionPatch.Read(cclDef), null, 0.5f, steamWired: false);
                drawing.SetGameParams(gameParams);
                drawing.GetAllPortReferences().Single(r => r.id == "autostoker.COAL_AMOUNT").SetPortReference(amount);
                drawing.GetAllPortReferences().Single(r => r.id == "autostoker.COAL_CONSUMPTION").SetPortReference(consumption);
                return drawing;
            }
            var container = MultiplayerStokerChecks.Container(800f);
            var direct = Drawing(container.amountReadOut, container.consumeExtIn);
            direct.Owe(100f);
            var atOnce = 800f - container.amountReadOut.Value;
            direct.Draw(0f, 0f, 0f);
            var passedOn = new Port("tenderCoal", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.FUEL, "CONSUME_EXT_IN"));
            var forwarded = Drawing(new Port("tenderCoal", new PortDefinition(PortType.READONLY_OUT, PortValueType.FUEL, "AMOUNT"), 800f), passedOn);
            forwarded.Owe(100f);
            var before = passedOn.Value;
            var kept = 0f;
            for (var i = 1; i < OilFeed.TicksRead; i++)
            {
                forwarded.Draw(0f, 0f, 0f);
                kept = Math.Max(kept, passedOn.Value);
            }
            var waiting = forwarded.Owed;
            forwarded.Draw(0f, 0f, 0f);
            Check(kept == 0f && waiting == 100f && forwarded.Owed == 0f, "and waits for a tender whose oil has not been read for a second, as one just coupled again");
            Check(Math.Abs(atOnce - 100f * direct.TenderPerFireboxKg) < 0.01f && Math.Abs(800f - container.amountReadOut.Value - atOnce) < 0.01f
                  && before == 0f && Math.Abs(passedOn.Value - atOnce) < 0.01f,
                $"oil a time skip burned leaves a tender's container at once ({atOnce:F0} units), and through a port passed on with the next draw, once either way");

            // The game's consumption set to nothing: nothing is taken, by the tick or for a skip.
            var free = MultiplayerStokerChecks.Container(800f);
            var unmetered = Drawing(free.amountReadOut, free.consumeExtIn);
            var nothing = new SimGameParams(false, false, false, 0f, 1f);
            unmetered.SetGameParams(nothing);
            var worth = unmetered.TenderFuel;
            unmetered.Owe(100f);
            unmetered.Draw(5f, 0f, 0.02f);
            free.Tick(0.02f);
            Check(nothing.ResourceConsumptionModifier == 0f && worth > 0f && unmetered.Owed == 0f && free.amountReadOut.Value == 800f,
                "with the game's resource consumption at nothing, a tender gives its oil up for nothing");

            // Saved between the two: the engine that kept the heat still owes the oil, once.
            RealisticOilFirebox Fire(OilFeed with)
            {
                var fire = new RealisticOilFirebox(fireboxDef, null);
                with?.Join(fire);
                return fire;
            }
            forwarded.Owe(100f);
            var owing = Fire(forwarded).GetSaveStateData();
            var after = Drawing(new Port("tenderCoal", new PortDefinition(PortType.READONLY_OUT, PortValueType.FUEL, "AMOUNT"), 800f), passedOn);
            var early = Fire(null);
            early.SetSaveStateData(owing);
            var resaved = early.GetSaveStateData();
            after.Join(early);
            var joined = after.Owed;
            passedOn.Value = 0f;
            for (var i = 0; i < OilFeed.TicksRead; i++)
                after.Draw(0f, 0f, 0f);
            var paid = passedOn.Value;
            after.Draw(0f, 0f, 0f);
            var settled = early.GetSaveStateData();
            Fire(after).SetSaveStateData(owing);
            Check(joined == 100f && after.Owed == 100f && Math.Abs(paid - atOnce) < 0.01f && passedOn.Value == 0f && (float)resaved["rfOilOwed"] == 100f
                  && settled["rfOilOwed"] == null && RealisticOilFirebox.ReturnToCoal(owing)["rfOilOwed"] == null,
                $"oil a time skip burned that a tender has not yet given is still owed after a save and reload, whichever is built first, and drawn once ({joined:F0} kg, {paid:F0} units)");

            var valve = new Port("stokerControl", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var tender = new Port("tenderCoal", new PortDefinition(PortType.READONLY_OUT, PortValueType.FUEL, "AMOUNT"), 5000f);
            var consume = new Port("tenderCoal", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.FUEL, "CONSUME_EXT_IN"));
            var atomizer = new Port(OilBurnerFit.Atomizer.Id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 0.3f);
            feed.GetAllPortReferences().Single(r => r.id == "autostoker.CONTROL").SetPortReference(valve);
            feed.GetAllPortReferences().Single(r => r.id == "autostoker.COAL_AMOUNT").SetPortReference(tender);
            feed.GetAllPortReferences().Single(r => r.id == "autostoker.COAL_CONSUMPTION").SetPortReference(consume);
            void Feed(string name, float value) =>
                oil.GetAllPortReferences().Single(r => r.id == $"{Id}.{name}").SetPortReference(
                    new Port("src", new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, name), value));
            // The draft a well-set fire of 0.92 kg/s wants: its design excess air.
            Feed("AIR_FLOW", 0.92f * FireModel.AirPerCoal);
            Feed("BOILER_PRESSURE", 15f);
            Feed("BOILER_TEMPERATURE", 198f);
            // Moving, so the stock steam-raising speedup (it burns fuel and
            // makes heat faster at a stand) stays out of the comparison.
            Feed("FORWARD_SPEED", 10f);
            feed.Join(oil);
            oil.AttachPorts(null, atomizer, null);

            P(oil, "IGNITION_EXT_IN").ExternalValueUpdate(1f);
            oil.Tick(0.02f);
            Check(oil.Model.Torch == 0f, "stock lighter cannot create synthetic oil lighting waste");
            oil.Model.OfferRag(30f);
            valve.Value = 0.4f;
            float tenderDrawn = 0f;
            for (var t = 0f; t < 30f; t += 0.02f)
            {
                consume.Value = 0f;
                oil.Tick(0.02f);
                feed.Tick(0.02f);
                tenderDrawn += consume.Value;
            }
            var burned = oil.Model.FeedRate;
            Check(P(oil, "FIRE_ON").Value == 1f && P(oil, "HEAT").Value > 1e6f && oil.Model.SootDensity < 0.2f,
                $"lit waste and oil with the atomizer light the fire ({P(oil, "HEAT").Value / 1e6f:F1} MW at {burned:F2} kg/s, soot {oil.Model.SootDensity:F2}, " +
                $"excess air {oil.Model.ExcessAir:F2}, atomizing {oil.Model.Atomizing:F2})");
            var feedSteam = feed.GetAllPorts().Single(p => p.id == "autostoker.STEAM_CONSUMPTION").Value;
            var fed = oil.Model.FeedRate * 30f;
            Check(tenderDrawn > 0f && Math.Abs(tenderDrawn - 0.5f * fed) < 0.25f * fed && feedSteam > 0f,
                $"the tender pays at the stoker's multiplier ({tenderDrawn:F1} units for about {fed:F1} kg) and the burner takes steam ({feedSteam:F3} kg/s)");

            var data = oil.GetSaveStateData();
            var loaded = new RealisticOilFirebox(fireboxDef, null);
            loaded.SetSaveStateData(data);
            // The oil fireman's mode is saved as the coal fireman's is, and
            // waits for his cab to be set up.
            var firemanSave = (JObject)data.DeepClone();
            firemanSave[RealisticFirebox.FiremanSaveKey] = (int)FiremanMode.Road;
            var manned = new RealisticOilFirebox(fireboxDef, null);
            manned.SetSaveStateData(firemanSave);
            Check(data[RealisticFirebox.FiremanSaveKey] == null && manned.SavedFiremanMode == FiremanMode.Road
                  && manned.GetSaveStateData().Value<int>(RealisticFirebox.FiremanSaveKey) == (int)FiremanMode.Road,
                $"the oil fireman's mode saves and loads ({manned.SavedFiremanMode}), and none is written while he is off");
            Check(loaded.Model.FireOn && Math.Abs(loaded.Model.BrickTemperature - oil.Model.BrickTemperature) < 1f
                  && Math.Abs(loaded.Model.OilTemperature - oil.Model.OilTemperature) < 0.1f,
                $"the oil fire saves and loads (brick {oil.Model.BrickTemperature:F0} C, oil {oil.Model.OilTemperature:F0} C)");

            // A saved stop, even with a stale cab on another peer. The guest
            // must never drive the port back over a new setting.
            oil.SetValveStop(0.4f, remote: true);
            oil.SetSaveStateData(oil.GetSaveStateData());
            var savedClient = Net.ClientCheck;
            try
            {
                Net.ClientCheck = () => true;
                valve.Value = 0f;
                feed.Tick(0.02f);
                var passive = valve.Value == 0f;
                Net.ClientCheck = () => false;
                oil.ValveGrab.Begin(1f, 0.4f);
                feed.Tick(0.02f);
                oil.Tick(0.02f);
                var heldOpen = valve.Value == 0f && oil.Model.FeedRate > 0f && consume.Value > 0f;
                oil.ValveGrab.Cancel();
                feed.Tick(0.02f);
                var returned = valve.Value == 0.4f;
                valve.Value = 0.7f;
                feed.Tick(0.6f);
                Check(passive && heldOpen && returned && valve.Value == 0.7f,
                    "only the simulator returns the released firing valve to its saved stop, and only while its port is below it");
                oil.SetValveStop(0f, remote: true);
                valve.Value = 0f;
                oil.SetValveStop(0.7f, remote: true);
                oil.SetValveStop(0.015f, remote: true);
                for (var i = 0; i < 1000; i++)
                {
                    feed.Tick(0.02f);
                    oil.Tick(0.02f);
                }
                Check(!oil.Stop.In && feed.FiringValve == 0f && oil.Model.FeedRate == 0f && consume.Value == 0f,
                    "after removing a saved stop, shutting the firing valve stops oil flow and tender draw despite a late guest click");
            }
            finally { Net.ClientCheck = savedClient; }

            // A dead engine (1 bar) has no steam to atomize its oil until a
            // shed's steam line is hooked up, whose steam is not the boiler's.
            var dead = new RealisticOilFirebox(fireboxDef, null);
            dead.SetGameParams(gameParams);
            void DeadFeed(string name, float value) =>
                dead.GetAllPortReferences().Single(r => r.id == $"{Id}.{name}").SetPortReference(
                    new Port("src", new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, name), value));
            DeadFeed("AIR_FLOW", 0.92f * FireModel.AirPerCoal);
            DeadFeed("BOILER_PRESSURE", 1f);
            DeadFeed("BOILER_TEMPERATURE", 25f);
            DeadFeed("FORWARD_SPEED", 0f);
            feed.Join(dead);
            var heater = new Port(OilBurnerFit.Heater.Id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 1f);
            dead.AttachPorts(null, atomizer, heater);
            valve.Value = 0f;
            for (var t = 0f; t < 1f; t += 0.02f)
                dead.Tick(0.02f);
            var coldOil = dead.Model.OilTemperature;
            dead.Model.OfferRag(30f);
            valve.Value = 0.4f;
            for (var t = 0f; t < 10f; t += 0.02f)
                dead.Tick(0.02f);
            var unlit = P(dead, "FIRE_ON").Value;
            var pooledCold = dead.Model.PooledOil;
            // On a stand's line, the heater warms the oil for ten minutes, then the fire is lit.
            RealisticOilFirebox.HouseLineOf = (_, _) => 1f;
            valve.Value = 0f;
            for (var t = 0f; t < 600f; t += 0.02f)
                dead.Tick(0.02f);
            var warmed = dead.Model.OilTemperature;
            dead.Model.OfferRag(30f);
            valve.Value = 0.4f;
            for (var t = 0f; t < 10f; t += 0.02f)
            {
                dead.Tick(0.02f);
                feed.Tick(0.02f);
            }
            var lineSteam = feed.GetAllPorts().Single(p => p.id == "autostoker.STEAM_CONSUMPTION").Value;
            Check(coldOil < 20f && unlit == 0f && pooledCold == 0f && P(dead, "FIRE_ON").Value == 1f && dead.Model.OnSteamLine && lineSteam == 0f,
                $"a dead engine's cold oil will not run and it will not light; on a shed's steam line its heater warms the oil " +
                $"({coldOil:F0} -> {warmed:F0} C in ten minutes) and it lights without drawing the boiler's steam " +
                $"({dead.Model.FeedRate:F2} kg/s of oil, atomizing {dead.Model.Atomizing:F2})");

            // The cab's shop steam valve alone puts no line on the burner; a stand's line does, as far as its valve is open.
            var valved = new RealisticOilFirebox(fireboxDef, null);
            valved.SetGameParams(gameParams);
            foreach (var reference in valved.GetAllPortReferences())
                reference.SetPortReference(new Port("src", new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, "OUT"),
                    reference.id.EndsWith("BOILER_PRESSURE") ? 1f : 0f));
            var shopSteam = new Port(OilBurnerFit.ShopSteam.Id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 1f);
            valved.AttachPorts(null, atomizer, heater, shopSteam);
            RealisticOilFirebox.HouseLineOf = (_, _) => 0f;
            for (var t = 0f; t < 2f; t += 0.02f)
                valved.Tick(0.02f);
            var cabOnly = valved.Model.OnSteamLine;
            RealisticOilFirebox.HouseLineOf = (_, _) => 0.5f;
            for (var t = 0f; t < 2f; t += 0.02f)
                valved.Tick(0.02f);
            Check(!cabOnly && valved.Model.OnSteamLine && Math.Abs(valved.SteamLineOpening - 0.5f) < 1e-4f,
                $"the cab's shop steam valve alone puts no line on the burner; a stand's line does, as far as its valve is open ({valved.SteamLineOpening:P0})");
            RealisticOilFirebox.HouseLineOf = (car, exhaust) => exhaust != null ? RealisticFiring.Shed.ShedConnections.BlowerLine(exhaust) : 0f;

            // The firing valve's stop: joined to its firebox, the feed never
            // gives the oil less than the stop, and the stop saves.
            var stopped = new RealisticOilFirebox(fireboxDef, null);
            feed.Join(stopped);
            valve.Value = 0f;
            stopped.Stop.Toggle(0.2f);
            var held = feed.FiringValve;
            var stopLoaded = new RealisticOilFirebox(fireboxDef, null);
            stopLoaded.SetSaveStateData(stopped.GetSaveStateData());
            stopped.Stop.Toggle(0f);
            Check(stopped.Feed == feed && Math.Abs(held - 0.2f) < 1e-4f && Math.Abs(stopLoaded.Stop.At - 0.2f) < 1e-4f && feed.FiringValve == 0f,
                $"with the firing valve's stop in, the lever shut gives {held:P0}, the stop saves and loads ({stopLoaded.Stop.At:P0}), and out it shuts");
        }

        // What a multiplayer host sends clients' views of a loco: captured from
        // the real parts and shown on fresh ones, it reads back the same.
        private static (Boiler Boiler, ExternalControl Right, ExternalControl Left, SimComponent[] Components, Port Water, Port Consumed)
            Jk3InjectorSetup(SimGameParams gameParams, float divisorValue = 0.5f, bool negative = false, bool invert = false, bool swap = false)
        {
            var right = new ExternalControl(new ExternalControlDefinition { ID = "injector", saveState = true });
            var left = new ExternalControl(new ExternalControlDefinition { ID = "injector2", saveState = true });
            var add = new ConfigurableAdd(new ConfigurableAddDefinition
            {
                ID = "injectorAdd", negativeA = negative,
                aReader = new PortReferenceDefinition(PortValueType.GENERIC, "INJECTOR1"),
                bReader = new PortReferenceDefinition(PortValueType.GENERIC, "INJECTOR2"),
                addReadOut = new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, "INJECTOR_X2"),
            });
            add.aReader.SetPortReference(swap ? left.controlExtIn : right.controlExtIn);
            add.bReader.SetPortReference(swap ? right.controlExtIn : left.controlExtIn);
            var divisor = new ConfigurablePorts(new ConfigurablePortsDefinition
            {
                ID = "injectorDivisor", ports = new[] { new PortDefinition(PortType.IN, PortValueType.GENERIC, "DIVISOR") },
                startingValues = new[] { divisorValue },
            });
            var normalized = new ConfigurableMultiplier(new ConfigurableMultiplierDefinition
            {
                ID = "injectorNormalized", invertB = invert,
                aReader = new PortReferenceDefinition(PortValueType.GENERIC, "INJECTOR_X2"),
                bReader = new PortReferenceDefinition(PortValueType.GENERIC, "DIVISOR"),
                mulReadOut = new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, "INJECTOR_NORMALIZED"),
            });
            normalized.aReader.SetPortReference(add.addReadOut);
            normalized.bReader.SetPortReference(divisor.ports[0]);
            var particles = new ConfigurablePorts(new ConfigurablePortsDefinition
            {
                ID = "injectorParticles", startingValues = new[] { 0f, 0f },
                ports = new[]
                {
                    new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, "INJECTOR_R_PARTICLES_CLAMP"),
                    new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, "INJECTOR_L_PARTICLES_CLAMP"),
                },
            });
            var boiler = new Boiler(new BoilerDefinition
            {
                ID = "boiler", diameter = 1.33f, length = 4.7f, capacityMultiplier = 0.85f,
                maxInjectorRate = 8f, waterConsumptionMultiplier = 1.5f,
                safetyValveOpeningPressure = 15f, safetyValveClosingPressure = 14.7f,
                spawnPressure = 15f, spawnWaterLevel = 4000f,
            });
            boiler.SetGameParams(gameParams);
            boiler.injectorControl.SetPortReference(normalized.mulReadOut);
            var water = new Port("tender", new PortDefinition(PortType.READONLY_OUT, PortValueType.WATER, "AMOUNT"), 8250f);
            var consumed = new Port("tender", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.WATER, "CONSUME_EXT_IN"));
            boiler.water.SetPortReference(water);
            boiler.waterConsumption.SetPortReference(consumed);
            return (boiler, right, left, new SimComponent[] { divisor, right, left, add, normalized, particles, boiler }, water, consumed);
        }

        // Emerald's LMS 8F 1.2.1, as its bundle wires it: injector1 (left) and
        // injector2 (right) added, halved by a constant port, into the
        // boiler's injector, the halved output typed as a cab control. Its LMS
        // 4F 1.1.1 wires the same graph to its own boiler (Lms4FChecks).
        internal static (Boiler Boiler, SimComponent[] Components)
            Lms8FInjectorSetup(SimGameParams gameParams, float factorValue = 0.5f, BoilerDefinition boilerDefinition = null, float tenderWater = 18000f)
        {
            var left = new ExternalControl(new ExternalControlDefinition { ID = "injector1", saveState = true });
            var right = new ExternalControl(new ExternalControlDefinition { ID = "injector2", saveState = true });
            var add = new ConfigurableAdd(new ConfigurableAddDefinition
            {
                ID = "injectoradding",
                aReader = new PortReferenceDefinition(PortValueType.CONTROL, "injector1"),
                bReader = new PortReferenceDefinition(PortValueType.CONTROL, "injector2"),
                addReadOut = new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "injectoradd"),
            });
            add.aReader.SetPortReference(left.controlExtIn);
            add.bReader.SetPortReference(right.controlExtIn);
            var factor = new ConfigurablePort(new ConfigurablePortDefinition
            {
                ID = "injector_multiplier", value = factorValue,
                port = new PortDefinition(PortType.EXTERNAL_IN, PortValueType.GENERIC, "multiplier"),
            });
            var calc = new ConfigurableMultiplier(new ConfigurableMultiplierDefinition
            {
                ID = "injector_calc",
                aReader = new PortReferenceDefinition(PortValueType.GENERIC, "injectoradd"),
                bReader = new PortReferenceDefinition(PortValueType.GENERIC, "multiplier"),
                mulReadOut = new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "injectorhalf"),
            });
            calc.aReader.SetPortReference(add.addReadOut);
            calc.bReader.SetPortReference(factor.GetAllPorts().Single());
            var boiler = new Boiler(boilerDefinition ?? new BoilerDefinition
            {
                ID = "boiler", diameter = 1.737f, length = 5.467f, capacityMultiplier = 0.85f,
                maxInjectorRate = 20f, waterConsumptionMultiplier = 2.5f,
                safetyValveOpeningPressure = 15.5f, safetyValveClosingPressure = 14.5f,
                spawnPressure = 15f, spawnWaterLevel = 9000f,
            });
            boiler.SetGameParams(gameParams);
            boiler.injectorControl.SetPortReference(calc.mulReadOut);
            var water = new Port("tenderWater", new PortDefinition(PortType.READONLY_OUT, PortValueType.WATER, "AMOUNT"), tenderWater);
            var consumed = new Port("tenderWater", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.WATER, "CONSUME_EXT_IN"));
            boiler.water.SetPortReference(water);
            boiler.waterConsumption.SetPortReference(consumed);
            return (boiler, new SimComponent[] { left, right, add, factor, calc, boiler });
        }

        private static void CheckLms8FInjectors(SimGameParams gameParams)
        {
            var setup = Lms8FInjectorSetup(gameParams);
            var hand = InjectorRig.FiremanControl(setup.Boiler, "em_lms_8f_loc_black", setup.Components);
            var changedFallback = Lms8FInjectorSetup(gameParams, factorValue: 1f);
            Check(hand != null && hand.id == "injector2.EXT_IN"
                  && InjectorRig.FiremanControl(changedFallback.Boiler, "em_lms_8f_loc_black", changedFallback.Components) == null,
                "the stock-injector 8F fireman uses the verified right cab valve even though its calculated average is typed as a control");
            var made = InjectorRig.TryCreate(null, setup.Boiler, "em_lms_8f_loc_black", setup.Components, out var note);
            InjectorRig.TryGet(setup.Boiler, out var rig);
            Check(made && rig != null && rig.Circuits.Count == 2
                  && rig.Circuits[0].Control.id == "injector2.EXT_IN" && rig.Circuits[1].Control.id == "injector1.EXT_IN",
                $"the LMS 8F's two injectors are each worked on their own, the fireman's right first ({note})");
            // With the water regulators added, the cab's own levers are the steam valves.
            var fitted = Lms8FInjectorSetup(gameParams);
            var waterRight = new ExternalControl(new ExternalControlDefinition { ID = InjectorValves.Water.Id, saveState = true });
            var waterLeft = new ExternalControl(new ExternalControlDefinition { ID = InjectorValves.WaterLeft.Id, saveState = true });
            InjectorRig.TryCreate(null, fitted.Boiler, "em_lms_8f_loc_black", fitted.Components.Concat(new SimComponent[] { waterRight, waterLeft }), out _);
            InjectorRig.TryGet(fitted.Boiler, out var swapped);
            var right = swapped?.Circuits[0];
            var steamLever = fitted.Components.OfType<ExternalControl>().Single(c => c.id == "injector2").controlExtIn;
            InjectorFlow Step(float seconds)
            {
                for (var t = 0f; t < seconds; t += 0.02f)
                    swapped.Simulate(0.02f);
                return right.Flow;
            }
            var opened = false;
            if (right != null && right.OwnLeverIsSteam && right.SteamValve == steamLever && right.WaterValve == waterRight.controlExtIn)
            {
                swapped.EndResume();
                waterRight.controlExtIn.Value = 0.6f;
                var gravity = Step(1f);
                steamLever.Value = InjectorSpec.SteamPrime;
                Step(2f);
                steamLever.Value = 1f;
                var feeding = Step(3f);
                opened = gravity.State == InjectorState.Off && gravity.Overflow > 0f && feeding.State == InjectorState.Working && feeding.WaterIn > 0f;
            }
            Check(opened, "the LMS 8F's own lever is the steam valve and the added regulator the water: water runs at the overflow, then it primes and feeds");
            // The tender's water valve to it, shut: no water, whatever the regulator.
            var starvedThenOpened = false;
            if (opened)
            {
                var tenderValve = new Port(InjectorValves.TenderWater.Id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 0f);
                right.TenderValve = tenderValve;
                var starved = Step(1f);
                starvedThenOpened = right.TenderValveShut && starved.State == InjectorState.NoWater && starved.WaterIn == 0f
                                    && swapped.OpenTenderValve(0) && tenderValve.Value >= 1f && !right.TenderValveShut;
            }
            Check(starvedThenOpened, "the LMS 8F tender's water valve shut starves its injector, and the fireman opens it");
            var changed = Lms8FInjectorSetup(gameParams, factorValue: 1f);
            InjectorRig.TryCreate(null, changed.Boiler, "em_lms_8f_loc_grey", changed.Components, out _);
            Check(!InjectorRig.TryGet(changed.Boiler, out var single) || single.Circuits.Count == 1,
                "a changed LMS 8F injector calculation is not taken for its two injectors");
        }

        private static bool SkipInjectorNeutralState() => false;

        private static void CheckInjectorNeutralState()
        {
            const string owner = "RealisticFiring.AdapterCheck.InjectorNeutralState";
            var harmony = new Harmony(owner);
            var reset = AccessTools.Method(typeof(DV.Simulation.Cars.BaseControlsOverrider), "SetNeutralState");
            var patch = typeof(InjectorSteamPatch).Assembly.GetType("RealisticFiring.Patches.InjectorNeutralStatePatch");
            if (patch != null) harmony.CreateClassProcessor(patch).Patch();
            Port Control(string id, float value) => new Port(id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), value);
            DV.Simulation.Cars.BaseControlsOverrider Fixture(Port[] ports, params Port[] stockResets)
            {
                // Run the actual stock reset with managed shells for its scene
                // objects; no Unity native methods or fee balances are needed.
                object Shell(Type type) => System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
                var flow = (SimulationFlow)Shell(typeof(SimulationFlow));
                AccessTools.Field(typeof(SimulationFlow), "AllPorts").SetValue(flow, ports);
                AccessTools.Field(typeof(SimulationFlow), "fullPortIdToPort").SetValue(flow,
                    new System.Collections.ObjectModel.ReadOnlyDictionary<string, Port>(ports.ToDictionary(p => p.id)));
                var car = (TrainCar)Shell(typeof(TrainCar));
                car.couplers = new[] { (Coupler)Shell(typeof(Coupler)), (Coupler)Shell(typeof(Coupler)) };
                var controls = (DV.Simulation.Cars.BaseControlsOverrider)Shell(typeof(DV.Simulation.Cars.BaseControlsOverrider));
                controls.car = car;
                controls.neutralStateSetters = stockResets.Select(p => new DV.Simulation.Cars.BaseControlsOverrider.PortSetter(p.id, 0f)).ToArray();
                AccessTools.Field(controls.GetType(), "simFlow").SetValue(controls, flow);
                return controls;
            }
            try
            {
                var debtReset = AccessTools.Method(typeof(DV.ServicePenalty.SimulatedCarDebtTracker), "TurnOffDebtSources");
                Check(PatchProcessor.GetOriginalInstructions(debtReset).Any(i => i.Calls(reset)),
                    "paying locomotive fees reaches the stock neutral-state reset");
                var water = Control("injector", .6f);
                var steam = Control(InjectorValves.Steam.Id, 1f);
                var unrelated = Control("rfStokerEngine", .7f);
                var controls = Fixture(new[] { water, steam, unrelated }, water);
                water.ExternalValueUpdate(0f);
                Check(steam.Value == 1f, "closing water by hand leaves separate steam available for manual operation");
                water.Value = .6f;
                var changes = 0;
                steam.ValueUpdatedInternally += _ => changes++;
                controls.SetNeutralState();
                Check(water.Value == 0f && steam.Value == 0f && unrelated.Value == .7f && changes == 1,
                    "fee shutdown closes water and added injector steam through normal port events, without changing unrelated controls");
                controls.SetNeutralState();
                Check(steam.Value == 0f && changes == 1, "repeated fee shutdown leaves injector steam shut without duplicate changes");

                var leftWater = Control("injector2", .7f);
                var leftSteam = Control(InjectorValves.SteamLeft.Id, .5f);
                water.Value = .6f; steam.Value = 1f;
                Fixture(new[] { water, leftWater, steam, leftSteam }, water, leftWater).SetNeutralState();
                Check(water.Value == 0f && leftWater.Value == 0f && steam.Value == 0f && leftSteam.Value == 0f,
                    "fee shutdown closes both separate injector steam levers on paired-injector engines");

                var addedWater = Control(InjectorValves.Water.Id, .6f);
                var addedLeftWater = Control(InjectorValves.WaterLeft.Id, .7f);
                water.Value = 1f; leftWater.Value = .5f;
                Fixture(new[] { water, leftWater, addedWater, addedLeftWater }, water, leftWater).SetNeutralState();
                Check(water.Value == 0f && leftWater.Value == 0f && addedWater.Value == 0f && addedLeftWater.Value == 0f,
                    "fee shutdown also closes the 8F's added water regulators when its stock steam levers are reset");

                water.Value = .6f;
                Fixture(new[] { water, unrelated }, water).SetNeutralState();
                Check(water.Value == 0f && unrelated.Value == .7f, "engines without separate injector valves keep the stock fee shutdown");
                AccessTools.Field(controls.GetType(), "simFlow").SetValue(controls, null);
                controls.neutralStateSetters = new DV.Simulation.Cars.BaseControlsOverrider.PortSetter[0];
                controls.SetNeutralState();
                Check(true, "neutral-state reset tolerates a missing simulation flow");

                water.Value = .6f; steam.Value = 1f;
                controls = Fixture(new[] { water, steam }, water);
                harmony.Patch(reset, prefix: new HarmonyMethod(typeof(Program), nameof(SkipInjectorNeutralState)));
                controls.SetNeutralState();
                Check(water.Value == .6f && steam.Value == 1f,
                    "a neutral-state reset canceled by another patch leaves injector controls unchanged");
            }
            finally { harmony.UnpatchAll(owner); }
        }

        // An engine fitted with its own injector steam valve: the stock lever
        // is the water valve, the new control shut, primed, or wide open.
        private static void CheckInjectorSteamValve(SimGameParams gameParams, string livery = "LocoS060")
        {
            var water = new Port("injector", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var tenderWater = new Port("tender", new PortDefinition(PortType.READONLY_OUT, PortValueType.WATER, "AMOUNT"), 40000f);
            var consumed = new Port("tender", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.WATER, "CONSUME_EXT_IN"));
            var steamControl = (ExternalControl)new ExternalControlDefinition { ID = InjectorValves.Steam.Id }.InstantiateImplementation();
            var def = new BoilerDefinition
            {
                ID = "boiler", diameter = 1.7f, length = 8.8f, capacityMultiplier = 0.85f, maxInjectorRate = 5f,
                waterConsumptionMultiplier = 4f, safetyValveOpeningPressure = 15f, safetyValveClosingPressure = 14.8f,
                spawnPressure = 13f, spawnWaterLevel = 9000f,
            };
            var boiler = (Boiler)def.InstantiateImplementation();
            boiler.SetGameParams(gameParams);
            boiler.GetAllPortReferences().Single(r => r.id == "boiler.INJECTOR").SetPortReference(water);
            boiler.GetAllPortReferences().Single(r => r.id == "boiler.WATER").SetPortReference(tenderWater);
            boiler.GetAllPortReferences().Single(r => r.id == "boiler.WATER_CONSUMPTION").SetPortReference(consumed);
            var made = InjectorRig.TryCreate(null, boiler, livery, new SimComponent[] { boiler, steamControl }, out var note);
            InjectorRig.TryGet(boiler, out var rig);
            var steam = steamControl.controlExtIn;
            InjectorFlow Run(float steamAt, float waterAt, float seconds)
            {
                steam.Value = steamAt;
                water.Value = waterAt;
                for (var t = 0f; t < seconds; t += 0.02f)
                {
                    consumed.Value = 0f;
                    rig.Simulate(0.02f);
                    rig.BoilerVessel.Update();
                }
                return rig.Circuits[0].Flow;
            }
            if (!made || rig == null || rig.Circuits[0].Added == null)
            {
                Check(false, $"{livery} gets its injector steam valve ({note})");
                return;
            }
            rig.EndResume();
            var gravity = Run(0f, 1f, 1f);
            var priming = Run(InjectorSpec.SteamPrime, 1f, .5f);
            Run(InjectorSpec.SteamPrime, 1f, 2.5f);
            var full = Run(1f, 1f, 2f);
            var part = Run(1f, 0.6f, 2f);
            var lifting = livery == "LocoS282A";
            Check(gravity.State == InjectorState.Off
                  && (lifting ? gravity.Overflow == 0f && gravity.TenderDraw == 0f : gravity.Overflow > 0f)
                  && rig.Circuits[0].Injector.Spec.Lifting == lifting
                  && priming.State == InjectorState.Priming && priming.Overflow > 0f && priming.SteamUsed > 0f && priming.WaterIn == 0f
                  && full.State == InjectorState.Working
                  && part.State == InjectorState.Working && Math.Abs(part.WaterIn / full.WaterIn - 0.6f) < 0.05f,
                $"{livery}: {(lifting ? "lifting steam is required before water appears" : "water runs by gravity before priming")} ({gravity.Overflow:F2} kg/s), " +
                $"then feeds as its water valve sets ({part.WaterIn:F2} kg/s at 60 %, {full.WaterIn:F2} wide open)");
            var stopped = Run(0f, 1f, 1f);
            Check(lifting ? stopped.TenderDraw == 0f && stopped.Overflow == 0f && stopped.WaterIn == 0f
                          : stopped.Overflow > 0f && stopped.WaterIn == 0f,
                $"{livery}: shutting steam {(lifting ? "stops lifting water with the handwheel still open" : "leaves gravity flow while the water valve is open")}");
            Check(rig.MaxDelivery == (lifting ? 6f : 2.7f), $"{livery} retains its existing rated injector capacity");
            if (lifting)
            {
                var portsBefore = Describe(boiler);
                InjectorRig.TryCreate(null, boiler, livery, new SimComponent[] { boiler }, out _);
                InjectorRig.TryGet(boiler, out var single);
                Check(single.Circuits[0].Added == null && single.Circuits[0].Injector.Spec.Lifting
                    && single.MaxDelivery == 6f && ReferenceEquals(single.Circuits[0].Control, water)
                    && Describe(boiler) == portsBefore,
                    "the S282 remains a lifting injector in single-control fallback without changing stock ports or delivery capacity");
                steam.Value = 1f;
                water.Value = .6f;
                InjectorRig.TryCreate(null, boiler, livery, new SimComponent[] { boiler, steamControl }, out _);
                InjectorRig.TryGet(boiler, out var resumed);
                resumed.Simulate(.02f);
                Check(resumed.Circuits[0].Injector.Spec.Lifting && resumed.Circuits[0].Flow.State == InjectorState.Working
                    && resumed.Circuits[0].Flow.WaterIn > 0f && steam.Value == 1f && water.Value == .6f,
                    "an S282 injector reconstructed with saved feeding controls resumes without re-priming or moving either valve");
                Check(InjectorValves.Lifting("Jk3A")
                    && new[] { "LocoS060", "em_lms_8f_loc_black", "em_lms_8f_loc_grey", "em_fowler_4f_44422", "em_fowler_4f_4027", "S464-730", "FEF-3", "S484-840A", "A.T.&S.F. 2901-A", "unknown", null }
                        .All(id => !InjectorValves.Lifting(id)),
                    "the JK3 keeps lifting and other released injector families stay unchanged");
            }
        }

        private static void CheckJk3Injectors(SimGameParams gameParams)
        {
            (InjectorRig Rig, ExternalControl RightWater, ExternalControl LeftWater) Fit(
                (Boiler Boiler, ExternalControl Right, ExternalControl Left, SimComponent[] Components, Port Water, Port Consumed) setup)
            {
                ExternalControl Valve(StokerJetControls.Valve valve) => new ExternalControl(
                    new ExternalControlDefinition { ID = valve.Id, saveState = true, defaultValue = valve.Default });
                var right = Valve(InjectorValves.Water);
                var left = Valve(InjectorValves.WaterLeft);
                // Old saves may still have the former steam controls, which must not work either injector.
                var added = new[] { Valve(InjectorValves.Steam), Valve(InjectorValves.SteamLeft), right, left };
                InjectorRig.TryCreate(null, setup.Boiler, "Jk3A", setup.Components.Concat(added), out _);
                InjectorRig.TryGet(setup.Boiler, out var rig);
                rig?.EndResume();
                return (rig, right, left);
            }
            void Tick(InjectorRig rig, float seconds)
            {
                for (var i = 0; i < (int)(seconds / 0.02f); i++)
                    rig.Simulate(0.02f);
            }
            var setup = Jk3InjectorSetup(gameParams);
            var stockHand = InjectorRig.FiremanControl(setup.Boiler, "Jk3A", setup.Components);
            var changed = Jk3InjectorSetup(gameParams, divisorValue: 1f);
            Check(ReferenceEquals(stockHand, setup.Right.controlExtIn)
                  && InjectorRig.FiremanControl(changed.Boiler, "Jk3A", changed.Components) == null,
                "without a realistic injector rig the JK3 fireman reaches the verified right cab valve, never its read-only average or a changed graph");
            Check(!InjectorRig.TryCreate(null, setup.Boiler, out _)
                  && !InjectorRig.TryCreate(null, setup.Boiler, "OtherLoco", setup.Components, out _),
                "calculated injector inputs remain stock without the JK3 livery and verified graph");
            foreach (var invalid in new[]
            {
                Jk3InjectorSetup(gameParams, divisorValue: 1f), Jk3InjectorSetup(gameParams, negative: true),
                Jk3InjectorSetup(gameParams, invert: true), Jk3InjectorSetup(gameParams, swap: true),
            })
                Check(!InjectorRig.TryCreate(null, invalid.Boiler, "Jk3A", invalid.Components, out _),
                    "a changed JK3 injector calculation retains stock behavior");
            Check(!InjectorRig.TryCreate(null, setup.Boiler, "Jk3A", setup.Components.Where(c => c.id != "injector2"), out _),
                "a missing JK3 valve retains stock behavior");

            var before = string.Join(";", setup.Components.Select(Describe));
            var (rig, rightWater, leftWater) = Fit(setup);
            Check(rig != null && rig.Circuits.Count == 2 && rig.Circuits.All(c => c.Injector.Spec.MaxDelivery == 2.5f)
                  && rig.Circuits.All(c => !c.FixedWater && c.OwnLeverIsSteam && c.Feed == c.WaterValve && c.Injector.Spec.Lifting)
                  && rig.Circuits[0].SteamValve == setup.Right.controlExtIn && rig.Circuits[0].WaterValve == rightWater.controlExtIn
                  && rig.Circuits[1].SteamValve == setup.Left.controlExtIn && rig.Circuits[1].WaterValve == leftWater.controlExtIn
                  && rig.MaxDelivery == 5f && before == string.Join(";", setup.Components.Select(Describe)),
                "JK3 has two 2.5 kg/s lifting injectors with separate water levers and unchanged native steam ports and defaults");
            rightWater.controlExtIn.Value = leftWater.controlExtIn.Value = 1f;
            setup.Right.controlExtIn.Value = InjectorSpec.SteamPrime;
            setup.Left.controlExtIn.Value = 1f;
            Tick(rig, 2f);
            // Once it sings, move to Feed so it delivers full flow.
            setup.Right.controlExtIn.Value = 1f;
            Tick(rig, 0.5f);
            Check(rig.Circuits[0].Flow.State == InjectorState.Working && rig.Circuits[1].Flow.State == InjectorState.Broken
                  && rig.Circuits[0].Flow.OverflowSteam == 0f && rig.Circuits[1].Flow.OverflowSteam > 0f
                  && rig.Circuits[1].Flow.InjectorTemperature > rig.Circuits[0].Flow.InjectorTemperature + 30f,
                "priming one JK3 steam handle does not prime the other; jet failure, heat, and overflow stay independent");
            rig.Simulate(0.02f);
            Check(Math.Abs(rig.Flow.WaterIn - 2.5f) < 0.001f && setup.Boiler.injectorFlowNormalizedReadOut.Value == 0.5f,
                "one working JK3 injector delivers half capacity and only its valve contributes to the boiler readout");
            var particles = setup.Components.OfType<ConfigurablePorts>().Single(c => c.id == "injectorParticles").ports;
            Check(particles[0].Value == 1f && particles[1].Value == 0f,
                "JK3's stock side particle readouts follow each injector's actual feed");
            rightWater.controlExtIn.Value = 0.6f;
            rig.Simulate(0.02f);
            Check(rig.Flow.WaterIn > 0f && rig.Flow.WaterIn < 2.5f && setup.Boiler.injectorFlowNormalizedReadOut.Value == 0.3f
                  && rig.Circuits[1].WaterInput == 1f && setup.Right.controlExtIn.Value == 1f,
                "partly closing the right JK3 water lever reduces its feed without moving steam or the left water lever");
            setup.Right.controlExtIn.Value = 0f;
            rig.Simulate(0.02f);
            Check(rig.Circuits[0].Flow.State == InjectorState.Off && rig.Circuits[1].Flow.State == InjectorState.Broken,
                "shutting one JK3 injector does not reset the other injector's broken jet");
            var description = FireController.Describe(rig);
            Check(description.Contains($"right injector steam Off, water {0.6f:P0}: off")
                  && description.Contains($"left injector steam Feed, water {1f:P0}: BROKEN"),
                "the overlay shows each JK3 injector's steam notch, water opening and state");
            Check(setup.Right.GetSaveStateData().Value<float>("val") == 0f
                  && setup.Left.GetSaveStateData().Value<float>("val") == 1f
                  && rightWater.GetSaveStateData().Value<float>("val") == 0.6f
                  && leftWater.GetSaveStateData().Value<float>("val") == 1f,
                "JK3 saves water openings separately from the two stock steam controls");

            var both = Jk3InjectorSetup(gameParams);
            var (bothRig, rightValve, leftValve) = Fit(both);
            rightValve.controlExtIn.Value = leftValve.controlExtIn.Value = 1f;
            both.Right.controlExtIn.Value = both.Left.controlExtIn.Value = InjectorSpec.SteamPrime;
            Tick(bothRig, 2f);
            both.Right.controlExtIn.Value = both.Left.controlExtIn.Value = 1f;
            var mass = bothRig.BoilerVessel.mass;
            both.Consumed.Value = 0f;
            bothRig.Simulate(0.5f);
            Check(Math.Abs(bothRig.Flow.WaterIn - 5f) < 0.001f && both.Boiler.injectorFlowNormalizedReadOut.Value == 1f
                  && Math.Abs(bothRig.BoilerVessel.mass - mass - (bothRig.Flow.WaterIn - bothRig.Flow.SteamUsed) * 0.5f) < 0.002f
                  && Math.Abs(both.Consumed.Value - bothRig.Flow.TenderDraw * 0.5f * 1.5f) < 0.001f,
                "both JK3 injectors deliver 5 kg/s total, with steam deducted and both tender draws reported once");
            leftValve.controlExtIn.Value = 0f;
            bothRig.Simulate(0.02f);
            Check(bothRig.Circuits[0].Flow.State == InjectorState.Working && Math.Abs(bothRig.Flow.WaterIn - 2.5f) < 0.001f
                  && bothRig.Circuits[1].Flow.State == InjectorState.NoWater && bothRig.Circuits[1].Flow.TenderDraw == 0f
                  && bothRig.Circuits[1].Flow.OverflowSteam > 0f && FireController.Describe(bothRig).Contains("open the water valve first"),
                "shutting the left JK3 water lever starves only that injector while the right keeps feeding");
            leftValve.controlExtIn.Value = 1f;
            both.Water.Value = 0.03f * 1.5f;
            both.Consumed.Value = 0f;
            bothRig.Simulate(0.5f);
            Check(bothRig.Flow.TenderDraw * 0.5f <= 0.03001f && both.Consumed.Value <= 0.04501f
                  && bothRig.Circuits[1].Flow.State == InjectorState.NoWater,
                "the paired JK3 injectors share the remaining tender water without overdrawing it");
            both.Water.Value = 8250f;
            var volume = (float)typeof(Boiler).GetField("totalVolume", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(both.Boiler);
            // These stock vessel readouts are the rig's pressure and space inputs.
            bothRig.BoilerVessel.waterVolume = volume - 1f;
            bothRig.Simulate(2f);
            Check(Math.Abs(bothRig.Flow.WaterIn * 2f - 1f) < 0.001f && bothRig.Circuits[1].Flow.WaterIn == 0f,
                "the JK3 injectors share the last kilogram of boiler space without overfilling it");
            bothRig.BoilerVessel.waterVolume = volume;
            bothRig.Simulate(0.02f);
            Check(bothRig.Flow.WaterIn == 0f && bothRig.Circuits.All(c => c.Flow.Overflow > 0f),
                "both JK3 injectors spill when the shared boiler has no room for more water");

            var client = Jk3InjectorSetup(gameParams);
            var clientRig = Fit(client).Rig;
            var data = ClientMirror.Capture(null, rig, null, null, null);
            ClientMirror.Apply(data, null, clientRig, null, null, null);
            Check(clientRig.Circuits.Select(c => c.Flow).SequenceEqual(rig.Circuits.Select(c => c.Flow))
                  && clientRig.Flow.Equals(rig.Flow),
                "multiplayer mirrors each JK3 injector's state, heat, and overflow by control port");
            both.Boiler.isBrokenReadOut.Value = 1f;
            bothRig.Simulate(0.02f);
            Check(bothRig.Circuits.All(c => c.Flow.State == InjectorState.Off) && bothRig.Flow.TenderDraw == 0f,
                "a broken JK3 boiler shuts down both injectors");
        }

        // A grate shaken on the host throws its cinders on a guest too, once, and only when it is shaken.
        private static void CheckMirroredCinders(SimGameParams gameParams, FireboxDefinition def)
        {
            var clock = RealisticFirebox.CindersClock;
            var now = 100.0;
            try
            {
                RealisticFirebox.CindersClock = () => now;
                var host = Create(def, gameParams);
                host.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 60f });
                var guest = Create(def, gameParams);
                var stack = new RealisticFiring.Visuals.CoalStack(null, guest);
                var readFire = AccessTools.Method(typeof(RealisticFiring.Visuals.CoalStack), "ReadFire");
                float Frame()
                {
                    var args = new object[] { 0.02f, default(RealisticStackEffects.StackReading) };
                    readFire.Invoke(stack, args);
                    return ((RealisticStackEffects.StackReading)args[1]).ShakenCoal;
                }
                byte[] Shaken(float kg)
                {
                    host.Model.MirrorShakeCinders(host.Model.ShakeCinders + kg);
                    return ClientMirror.Capture(host, null, null, null, null);
                }
                void Hear(byte[] state) => ClientMirror.Apply(state, guest, null, null, null, null);

                // Shaken before the guest came.
                var before = Shaken(5f);
                var unheard = Frame();
                Hear(before);
                var atJoin = Frame();
                var round = guest.Model.ShakeCinders == host.Model.ShakeCinders && host.Model.ShakeCinders == 5f;
                now += 0.25;
                var shake = Shaken(0.4f);
                Hear(shake);
                var burst = Frame();
                var after = Frame();
                round &= guest.Model.ShakeCinders == host.Model.ShakeCinders;
                // An older state landing late, then the latest again.
                now += 0.25;
                Hear(before);
                var late = Frame();
                Hear(shake);
                var repeated = Frame();
                // Out of reach while it was shaken.
                now += 60;
                Hear(Shaken(2f));
                var back = Frame();
                now += 0.25;
                Hear(Shaken(0.3f));
                var next = Frame();
                Check(round && unheard == 0f && atJoin == 0f && Math.Abs(burst - 0.4f) < 1e-4f && after == 0f && late == 0f && repeated == 0f
                      && back == 0f && Math.Abs(next - 0.3f) < 1e-4f,
                    $"a grate shaken on the host throws its cinders at a guest's stack once ({burst:F2} kg, then {after:F2}), and not for a shake before the guest came ({atJoin:F2}) " +
                    $"or while out of reach ({back:F2}), nor again for a state that lands late ({late:F2}, {repeated:F2}); the next does ({next:F2})");

                // More than one state before the stack is first drawn, at the join and after a gap, and between two frames.
                guest = Create(def, gameParams);
                stack = new RealisticFiring.Visuals.CoalStack(null, guest);
                host = Create(def, gameParams);
                host.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 60f });
                Hear(Shaken(5f));
                now += 0.25;
                Hear(Shaken(0.4f));
                var kept = Frame();
                var keptOnce = Frame();
                now += 0.25;
                Hear(Shaken(0.1f));
                now += 0.25;
                Hear(Shaken(0.2f));
                Hear(Shaken(0f));
                var both = Frame();
                // Shaken as it was last heard, not drawn; then away, and a shake of its own on the return.
                now += 0.25;
                Hear(Shaken(0.15f));
                now += 60;
                Hear(Shaken(3f));
                now += 0.25;
                Hear(Shaken(0.25f));
                var returned = Frame();
                var settled = Frame();
                // And a stack made since has nothing left to throw.
                var second = (StackReading: default(RealisticStackEffects.StackReading), Stack: new RealisticFiring.Visuals.CoalStack(null, guest));
                var secondArgs = new object[] { 0.02f, second.StackReading };
                readFire.Invoke(second.Stack, secondArgs);
                Check(Math.Abs(kept - 0.4f) < 1e-4f && keptOnce == 0f && Math.Abs(both - 0.3f) < 1e-4f && Math.Abs(returned - 0.4f) < 1e-4f && settled == 0f
                      && ((RealisticStackEffects.StackReading)secondArgs[1]).ShakenCoal == 0f && guest.Model.ShakeCinders == host.Model.ShakeCinders,
                    $"a shake heard before the stack is drawn is kept for it ({kept:F2} kg, then {keptOnce:F2}; {both:F2} of two; {returned:F2} across a gap, which itself throws none)");
            }
            finally
            {
                RealisticFirebox.CindersClock = clock;
            }
        }

        private static void CheckClientMirror(SimGameParams gameParams, FireboxDefinition def)
        {
            var host = Create(def, gameParams);
            host.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 40f });
            host.DeliverShovelful(5f, GrateZone.Front);
            host.LastStoker = new StokerFlow { Fed = 0.4f, Jammed = true, ManifoldPressure = 3.2f, TableCoal = 2f, TableFill = .6f, TableNeedsClearing = true };
            host.StokerEngineSpeed = 0.6f;

            Boiler NewBoiler()
            {
                var boilerDef = new BoilerDefinition
                {
                    ID = "boiler", diameter = 1.7f, length = 8.8f, capacityMultiplier = 0.85f, maxInjectorRate = 20f,
                    waterConsumptionMultiplier = 4f, safetyValveOpeningPressure = 15f, safetyValveClosingPressure = 14.8f,
                    spawnPressure = 12f, spawnWaterLevel = 9000f, crownSheetNormalizedWaterLevel = 0.6f,
                };
                var boiler = (Boiler)boilerDef.InstantiateImplementation();
                boiler.SetGameParams(gameParams);
                boiler.GetAllPortReferences().Single(r => r.id == "boiler.INJECTOR")
                    .SetPortReference(new Port("injector", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN")));
                return boiler;
            }
            var hostBoiler = NewBoiler();
            InjectorRig.TryCreate(null, hostBoiler, out _);
            InjectorRig.TryGet(hostBoiler, out var hostRig);
            hostRig.Flow = new InjectorFlow { State = InjectorState.Priming, Overflow = 1.3f, OverflowSteam = 0.2f, WaterIn = 0f };
            hostRig.HoseIn = true;
            hostRig.HoseOpening = 0.7f;
            hostRig.HoseFilling = true;
            var hostWater = BoilerWaterRig.Create(hostBoiler, null, BoilerWaterRig.Guard.FusiblePlug);
            hostWater.MeltPlug();
            hostWater.PlugVent = 0.8f;
            var oilDef = new FireboxDefinition { ID = Id, maxCoalCapacity = 200f, burnTime = 100f, efficiencyAtMaxCombustion = 0.6f };
            var hostOil = new RealisticOilFirebox(oilDef, null);
            hostOil.Model.PrepareFire();

            host.Model.AddWood(StarterFuel.PieceMass, GrateZone.UnderDoor);
            host.Model.AddRag(0.03f, true, GrateZone.UnderDoor);
            var data = ClientMirror.Capture(host, hostRig, hostWater, null, hostOil);

            var client = Create(def, gameParams);
            var clientBoiler = NewBoiler();
            InjectorRig.TryCreate(null, clientBoiler, out _);
            InjectorRig.TryGet(clientBoiler, out var clientRig);
            var clientWater = BoilerWaterRig.Create(clientBoiler, null, BoilerWaterRig.Guard.FusiblePlug);
            var clientOil = new RealisticOilFirebox(oilDef, null);
            ClientMirror.Apply(data, client, clientRig, clientWater, null, clientOil);
            Check(host.Model.SaveStarters().SequenceEqual(client.Model.SaveStarters()), "starter fuel and rag state mirror without refilling");

            Check(client.Model.FireOn && client.Model.SaveZones().SequenceEqual(host.Model.SaveZones())
                  && client.LastStoker is StokerFlow flow && flow.Jammed && flow.Fed == 0.4f && client.StokerEngineSpeed == 0.6f
                  && client.StokerTableCoal == 2f && client.StokerTableLoaded,
                $"a client's view gets the host's bed zone by zone and its stoker's reading ({data.Length} bytes; " +
                $"front zone {client.Model.Zones[(int)GrateZone.Front].Coal:F1} kg)");
            Check(clientRig.Flow.State == InjectorState.Priming && clientRig.Flow.Overflow == 1.3f
                  && clientRig.HoseFilling && clientRig.HoseIn && clientRig.HoseOpening == 0.7f
                  && clientWater.Plug.Melted && clientWater.PlugVent == 0.8f,
                "and the injector's overflow, the hose, and the melted plug's blow");
            Check(clientOil.Model.Snapshot().Equals(hostOil.Model.Snapshot()), "and the oil fire's state");

            CheckMirroredCinders(gameParams, def);

            // Damaged state from the wire is dropped, section by section,
            // without throwing or reading one section into the next (audit
            // 2026-10-10: a one-byte payload threw out of the decoder).
            bool Survives(byte[] bytes)
            {
                try
                {
                    ClientMirror.Apply(bytes, client, clientRig, clientWater, null, clientOil);
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }
            var incompatible = (byte[])data.Clone();
            incompatible[3] ^= 1;
            client.StokerEngineSpeed = .2f;
            var mismatchOk = Survives(incompatible) && client.StokerEngineSpeed == .2f;
            var legacy = data.Skip(ClientMirror.HeaderSize).ToArray();
            mismatchOk &= Survives(legacy) && client.StokerEngineSpeed == .2f;
            Check(mismatchOk && ClientMirror.Capture(null, null, null, null, null) == null,
                "incompatible or legacy mirror layouts are rejected before any state changes; empty captures stay empty");
            var injectorAt = ClientMirror.HeaderSize;
            while (data[injectorAt] != 2)
                injectorAt += 3 + (data[injectorAt + 1] | data[injectorAt + 2] << 8);
            var injectorLength = data[injectorAt + 1] | data[injectorAt + 2] << 8;
            // The injector section with a NaN for its first float and the rest
            // of the stream intact: the injector is left alone, the others apply.
            var poisoned = (byte[])data.Clone();
            var nan = BitConverter.GetBytes(float.NaN);
            Array.Copy(nan, 0, poisoned, injectorAt + 3 + 4, 4);
            clientRig.Flow = new InjectorFlow { State = InjectorState.Off };
            client.StokerEngineSpeed = 0f;
            var poisonedOk = Survives(poisoned) && clientRig.Flow.State == InjectorState.Off && client.StokerEngineSpeed == 0.6f;
            // A section that claims to be shorter than it reads: it fails alone.
            var shortened = (byte[])data.Clone();
            shortened[injectorAt + 1] = 8;
            shortened[injectorAt + 2] = 0;
            var tail = data.Length - (injectorAt + 3 + injectorLength);
            var shortStream = new byte[injectorAt + 3 + 8 + tail];
            Array.Copy(shortened, 0, shortStream, 0, injectorAt + 3 + 8);
            Array.Copy(data, injectorAt + 3 + injectorLength, shortStream, injectorAt + 3 + 8, tail);
            clientWater.PlugVent = 0f;
            var shortOk = Survives(shortStream) && clientWater.PlugVent == 0.8f;
            byte[] Framed(params byte[] sections) => data.Take(ClientMirror.HeaderSize).Concat(sections).ToArray();
            client.StokerEngineSpeed = 0f;
            var unknownThenGood = Framed(new byte[] { 99, 2, 0, 7, 7 }.Concat(legacy).ToArray());
            var unknownOk = Survives(unknownThenGood) && client.StokerEngineSpeed == .6f;
            Check(Survives(Framed(1)) && Survives(Framed(1, 200)) && Survives(Framed(1, 255, 255, 0))
                  && unknownOk && Survives(data.Take(ClientMirror.HeaderSize - 1).ToArray()) && poisonedOk && shortOk,
                "damaged state from the host is dropped section by section: a broken header, a length past the end, an unknown tag, " +
                "a NaN, and a section shorter than it reads, the good sections still applied");
        }

        // The Hudson's booster in the sim: between the main engine's torque and
        // the traction, on the steam chest and the reverser, dropping its latch
        // when the reverser is hooked up.
        private static void CheckBooster()
        {
            var def = new RealisticBoosterDefinition
            {
                ID = BoosterFit.BoosterId,
                MinCutoff = 0.05f,
                MaxCutoff = 0.9f,
                TrailerLoad = 25174f,
                DrivingAxles = 3,
                FrictionCoefficient = 0.3f, // the Hudson's
            };
            var booster = new RealisticBooster(def, null);
            Port Out(string id, PortValueType type, float value) =>
                new Port(id, new PortDefinition(PortType.READONLY_OUT, type, "OUT"), value);
            var main = Out("steamEngine", PortValueType.TORQUE, 100000f);
            var chest = Out("chest", PortValueType.PRESSURE, 1f + 250f / 14.5038f);
            var boilerPressure = Out("boiler", PortValueType.PRESSURE, 19f);
            var reverser = Out("reverser", PortValueType.CONTROL, 1f);
            var latch = new Port(BoosterFit.Latch.Id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var idle = new Port(BoosterFit.Idle.Id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            void Wire(PortReferenceDefinition reference, Port port) =>
                booster.GetAllPortReferences().Single(r => r.id == $"{def.ID}.{reference.ID}").SetPortReference(port);
            Wire(def.MainTorque, main);
            Wire(def.ChestPressure, chest);
            Wire(def.BoilerPressure, boilerPressure);
            Wire(def.Reverser, reverser);
            Wire(def.Latch, latch);
            Wire(def.Idle, idle);
            var torque = booster.GetAllPorts().Single(port => port.id == $"{def.ID}.{def.TorqueOut.ID}");

            Run(booster, 1f);
            Check(Math.Abs(torque.Value - main.Value) < 1f, $"cut out, the booster passes the main engine's torque through ({torque.Value:F0} N·m)");
            // The Engine page's row (F6 and the tablet) as each state comes (audit 2026-11-21: an idling booster read "up").
            var rows = new List<string> { FireOverlay.BoosterRow(booster).Value };

            idle.Value = 1f;
            Run(booster, 180f);
            rows.Add(FireOverlay.BoosterRow(booster).Value);
            var idlingState = booster.Flow.State;
            idle.Value = 0f;
            Run(booster, 20f);
            latch.Value = 1f;
            Run(booster, 1f);
            rows.Add(FireOverlay.BoosterRow(booster).Value);
            var cocksState = booster.Flow.State;
            Run(booster, 24f);
            rows.Add(FireOverlay.BoosterRow(booster).Value);
            var working = FireOverlay.BoosterRow(booster);
            var added = (torque.Value - main.Value) / 4.44822f;
            Check(booster.Model.State == BoosterState.Working && added > 11900f && added < 12300f,
                $"idled, then latched in at a stand with the reverser forward, it adds {added:F0} lb on a 1 m wheel after its cocks close");

            reverser.Value = 0.5f;
            Run(booster, 0.5f);
            rows.Add(FireOverlay.BoosterRow(booster).Value);
            Check(latch.Value == 0f && booster.Model.State == BoosterState.CutOut && Math.Abs(torque.Value - main.Value) < 1f,
                "hooking the reverser back drops the cab's latch and cuts it out");
            Check(idlingState == BoosterState.Idling && cocksState == BoosterState.CocksOpen
                  && rows[0] == "down, cut out · warm 0%"
                  && System.Text.RegularExpressions.Regex.IsMatch(rows[1], @"^down, idling · warm \d+%$")
                  && System.Text.RegularExpressions.Regex.IsMatch(rows[2], @"^up, cocks open · [\d,]+ lb · priming$|^up, cocks open · [\d,]+ lb$")
                  && System.Text.RegularExpressions.Regex.IsMatch(rows[3], @"^up, working · 1[12],\d{3} lb$") && working.Level == null
                  && rows[4].StartsWith("down, cut out · warm ") && rows.All(r => r.Length <= 36),
                "the Engine page's booster row says what it does: " + string.Join(" | ", rows));
        }

        // The replacement for CCL's stoker, against CCL's own, on the S464-730's
        // figures: 10 tender kg/s, firebox multiplier 4.
        private static void CheckStoker(SimGameParams gameParams, FireboxDefinition fireboxDef)
        {
            var dv = Environment.GetEnvironmentVariable("DV_INSTALL_DIR")
                     ?? Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "", ".local/share/Steam/steamapps/common/Derail Valley");
            var importer = Path.Combine(dv, "Mods", "DVCustomCarLoader", "CCL.Importer.dll");
            if (!File.Exists(importer))
            {
                Console.WriteLine("skip stoker checks: Custom Car Loader is not installed");
                return;
            }
            var cclDefType = Assembly.LoadFrom(importer).GetType("CCL.Importer.Components.Simulation.SteamMechanicalStokerDefinitionInternal");
            var cclDef = (SimComponentDefinition)Activator.CreateInstance(cclDefType);
            cclDef.ID = "autostoker";
            var ccl = cclDef.InstantiateImplementation();
            var values = StokerDefinitionPatch.Read(cclDef);
            const float multiplier = 4f;
            var mine = new RealisticStoker(values, null, multiplier, steamWired: false);
            mine.SetGameParams(gameParams);
            Check(Describe(ccl) == Describe(mine) && ccl.id == mine.id,
                $"the stoker keeps CCL's ID, ports, and references ({ccl.GetAllPorts().Count} ports, {ccl.GetAllPortReferences().Count} references)");

            // The mod's own stoker (the S282's retrofit) has the same contract.
            var ownDef = new RealisticStokerDefinition { ID = "autostoker", MaxTransferRate = 10f, CoalMultiplier = multiplier };
            var own = new RealisticStoker(ownDef.Values(), null, multiplier, steamWired: false);
            Check(Describe(ccl) == Describe(own),
                "the mod's own stoker for the S282 has CCL's stoker's ports and references");

            var boilerDef = new BoilerDefinition
            {
                ID = "boiler", diameter = 2.3f, length = 13f, capacityMultiplier = 0.85f, maxInjectorRate = 36f,
                waterConsumptionMultiplier = 1.5f, safetyValveOpeningPressure = 20.3f, safetyValveClosingPressure = 20f,
                spawnPressure = 15f, spawnWaterLevel = 36000f,
            };
            var boiler = (Boiler)boilerDef.InstantiateImplementation();
            boiler.SetGameParams(gameParams);
            var vessel = InjectorRig.VesselOf(boiler);

            var throttle = new Port("stokerControl", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 1f);
            var pressure = new Port("boilerGauge", new PortDefinition(PortType.READONLY_OUT, PortValueType.PRESSURE, "PRESSURE"), 15f);
            var tender = new Port("tenderCoal", new PortDefinition(PortType.READONLY_OUT, PortValueType.COAL, "AMOUNT"), 10000f);
            var consume = new Port("tenderCoal", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.COAL, "CONSUME_EXT_IN"));

            void Connect(SimComponent stoker, SimComponent firebox)
            {
                PortReference R(string name) => stoker.GetAllPortReferences().Single(r => r.id == $"autostoker.{name}");
                R("CONTROL").SetPortReference(throttle);
                R("STEAM_PRESSURE").SetPortReference(pressure);
                R("COAL_AMOUNT").SetPortReference(tender);
                R("COAL_CONSUMPTION").SetPortReference(consume);
                R("FIREBOX_COAL_LEVEL").SetPortReference(firebox.GetAllPorts().Single(p => p.id == $"{Id}.COAL_LEVEL"));
                R("FIREBOX_COAL_CAPACITY").SetPortReference(firebox.GetAllPorts().Single(p => p.id == $"{Id}.COAL_CAPACITY"));
                R("FIREBOX_COAL_CONTROL").SetPortReference(firebox.GetAllPorts().Single(p => p.id == $"{Id}.COAL_CONTROL_EXT_IN"));
            }

            var zoned = Create(fireboxDef, gameParams);
            zoned.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 10f });
            Connect(mine, zoned);
            mine.Attach(zoned, boiler);
            var steamBefore = vessel.mass;
            float drawn = 0f, consumed = 0f, steam = 0f;
            for (var t = 0f; t < 6f; t += 0.02f)
            {
                consume.Value = 0f;
                mine.Tick(0.02f);
                consumed += consume.Value;
                drawn += zoned.LastStoker.Value.Drawn;
                steam += zoned.LastStoker.Value.SteamUsed * 0.02f;
            }
            var zones = zoned.Model.Zones;
            Check(mine.FeedsZonedFire && drawn > 1f && Math.Abs(consumed - multiplier * drawn) < 0.01f * consumed
                  && zones[(int)GrateZone.Front].Coal > zones[(int)GrateZone.UnderDoor].Coal,
                $"it throws coal onto the zones and takes {multiplier:F0} tender kg per firebox kg ({drawn:F1} kg fed, {consumed:F1} tender kg)");
            Check(steamBefore - vessel.mass > 0f && Math.Abs(steamBefore - vessel.mass - steam) < RealisticStoker.SteamLot + 0.02f * steam
                  && mine.GetAllPorts().Single(p => p.id == "autostoker.STOKING_NORMALIZED").Value > 0.6f,
                $"its engine runs and takes its steam from the boiler ({steam:F2} kg in 6 s, {steamBefore - vessel.mass:F2} kg taken)");

            // With the cab's jet valves, the stoker follows them: master shut
            // drops the coal at the door.
            var jets = StokerJetControls.Valves
                .Select(v => new Port(v.Id, new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), v.Default))
                .ToArray();
            jets[0].Value = 0f;
            var heel = Create(fireboxDef, gameParams);
            heel.SetSaveStateData(new JObject { ["fireOn"] = true, ["coalMass"] = 0.1f });
            var valved = new RealisticStoker(values, null, multiplier, steamWired: true);
            valved.SetGameParams(gameParams);
            Connect(valved, heel);
            valved.Attach(heel, boiler);
            valved.AttachJets(jets);
            for (var t = 0f; t < 6f; t += 0.02f)
                valved.Tick(0.02f);
            var heelZones = heel.Model.Zones;
            var backRow = heelZones[(int)GrateZone.BackLeft].Coal + heelZones[(int)GrateZone.UnderDoor].Coal + heelZones[(int)GrateZone.BackRight].Coal;
            Check(heel.LastStoker.Value.ManifoldPressure == 0f && backRow > 0.75f * heel.Model.CoalMass,
                $"it follows the cab's jet valves: master jet shut, {backRow / heel.Model.CoalMass:P0} of the coal lands at the door");

            // Without the zoned fire, coal goes through a stock firebox's port.
            var stock = new Firebox(fireboxDef);
            stock.SetGameParams(gameParams);
            var fallback = new RealisticStoker(values, null, multiplier, steamWired: true);
            fallback.SetGameParams(gameParams);
            Connect(fallback, stock);
            fallback.Attach(null, boiler);
            var stockConsumed = 0f;
            for (var t = 0f; t < 6f; t += 0.02f)
            {
                consume.Value = 0f;
                fallback.Tick(0.02f);
                stockConsumed += consume.Value;
            }
            var stockCoal = P(stock, "COAL_LEVEL").Value;
            Check(!fallback.FeedsZonedFire && stockCoal > 1f && Math.Abs(stockConsumed - multiplier * stockCoal) < 0.01f * stockConsumed,
                $"without the zoned fire it feeds a stock firebox's port at the right multiplier ({stockCoal:F1} kg, {stockConsumed:F1} tender kg)");
            var heldFuel = fallback.Model.Spec.MaxFeedRate * fallback.Model.Spec.TableCapacitySeconds;
            fallback.Model.RestoreState(new StokerState { TableCoal = heldFuel, Packing = .8f });
            for (var t = 0f; t < 5f; t += .02f) fallback.Tick(.02f);
            Check(fallback.Model.EngineSpeed > .5f && fallback.Model.TableCoal == heldFuel,
                "stock-firebox fallback keeps running while preserving table fuel from a formerly zoned fire");

            // A jam survives a save, whether the stoker loads before or after
            // its model is built (audit 2026-10-10: a recreated stoker came
            // back unjammed).
            valved.Model.Jam();
            var jamSave = valved.GetSaveStateData();
            var early = new RealisticStoker(values, null, multiplier, steamWired: true);
            early.SetGameParams(gameParams);
            Connect(early, heel);
            early.SetSaveStateData(jamSave);
            early.Attach(heel, boiler);
            var late = new RealisticStoker(values, null, multiplier, steamWired: true);
            late.SetGameParams(gameParams);
            Connect(late, heel);
            late.Attach(heel, boiler);
            late.SetSaveStateData(jamSave);
            var clear = new RealisticStoker(values, null, multiplier, steamWired: true);
            clear.SetGameParams(gameParams);
            Connect(clear, heel);
            clear.Attach(heel, boiler);
            clear.SetSaveStateData(new JObject());
            Check(valved.HasSaveData && jamSave.Value<bool>(RealisticStoker.JammedSaveKey) && early.Model.Jammed && late.Model.Jammed
                  && !clear.Model.Jammed && clear.GetSaveStateData()[RealisticStoker.JammedSaveKey] == null,
                "a jammed stoker stays jammed through a save and a recreated stoker; a clear one saves nothing");

            var operatingLever = new Port(StokerJetControls.Reverse.PortId,
                new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 1f);
            valved.Attach(heel, boiler, operatingLever);
            early.Attach(heel, boiler, operatingLever);
            valved.Model.RestoreState(new StokerState { TableCoal = 1.5f, TableFines = .6f, TableWater = .1f,
                Packing = .7f, TableWarmth = .4f, TableCake = .2f, Jammed = true, PackingJam = true,
                TurnsToClear = 5f, Reversed = 1f, TableNeedsClearing = true });
            var wetSave = valved.GetSaveStateData();
            early.SetSaveStateData(wetSave);
            var beforeBuild = new RealisticStoker(values, null, multiplier, steamWired: true);
            beforeBuild.SetGameParams(gameParams); Connect(beforeBuild, heel);
            beforeBuild.SetSaveStateData(wetSave); beforeBuild.Attach(heel, boiler, operatingLever);
            var stored = early.Model.CaptureState(); var built = beforeBuild.Model.CaptureState();
            Check(stored.TableCoal == 1.5f && built.TableCoal == 1.5f && stored.TableFines == .6f && built.TableWater == .1f
                  && early.Model.Spec.PackingJams && beforeBuild.Model.Spec.PackingJams
                  && stored.Packing == .7f && built.Packing == .7f && built.TableCake == .2f && stored.Reversed == 1f && built.TurnsToClear == 5f
                  && stored.PackingJam && built.Jammed && stored.TableNeedsClearing && built.TableNeedsClearing,
                "stoker fuel, fine mix, water, packing, coating and reversal progress round-trip before and after model creation");
            var withoutLever = new RealisticStoker(values, null, multiplier, steamWired: true);
            withoutLever.SetGameParams(gameParams); Connect(withoutLever, heel);
            withoutLever.SetSaveStateData(wetSave); withoutLever.Attach(heel, boiler);
            var noPacking = withoutLever.Model.CaptureState();
            Check(!withoutLever.Model.Spec.PackingJams && noPacking.Packing == 0f
                  && noPacking.TableCoal == stored.TableCoal && noPacking.TableFines == stored.TableFines
                  && noPacking.TableWater == stored.TableWater && noPacking.TableCake == stored.TableCake,
                "without a reversing lever, loading clears disabled packing while preserving table fuel, fines, water and coating");
            early.SetSaveStateData(new JObject { [RealisticStoker.JammedSaveKey] = true,
                [RealisticStoker.HandlingSaveKey] = new JObject { ["TableCoal"] = "bad" } });
            Check(early.Model.Jammed && early.Model.TableCoal == 0f,
                "malformed new stoker data falls back to the old jam key without injecting fuel or aborting load");
        }

        // The plume's particles and the firebox's airflow are worked out
        // beside the main thread: Unity answers only the main thread.
        private static void CheckWorkers()
        {
            var flow = typeof(RealisticFiring.Visuals.FireboxVolume).GetNestedType("FlowWork", BindingFlags.NonPublic).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var (work, what, least) in new[] { (AccessTools.Method(typeof(ChimneyPlume), "WorkPass"), "plume's pass", 60), (flow, "firebox's airflow", 10) })
            {
                var native = WorkerCode.NativeCalls(work);
                var reached = WorkerCode.Reached(work);
                Check(native.Count == 0 && reached > least,
                    $"the {what} on a worker asks nothing of Unity's main thread ({reached} methods followed{(native.Count > 0 ? "; it calls " + string.Join(", ", native) : "")})");
            }
        }

        private static void CheckRearrangedBoost()
        {
            var def = new FireboxDefinition { ID = Id, maxCoalCapacity = 150f, burnTime = 120f };
            var fire = Create(def, new SimGameParams(false, false, false, 1f, 1f));
            fire.LayBurningBed(78f);
            var graph = new SimComponent[] { fire };
            var view = RearrangedPowerBoost.Fireboxes(graph).Single();
            var native = new Firebox(def);
            var initial = fire.Model.ReferenceZoneMass;
            Check(view == RearrangedPowerBoost.Fireboxes(graph).Single() && graph.Single() == fire
                  && RearrangedPowerBoost.Fireboxes(new[] { native }).Single() == native,
                "Rearranged binds one stable native firebox view without changing the graph or native fireboxes");
            RearrangedPowerBoost.Written(view, 180f);
            var shovel = AccessTools.Field(typeof(RealisticFirebox), "shovel");
            var boosted = (ShovelDelivery)shovel.GetValue(fire);
            RearrangedPowerBoost.Written(view, 180f);
            Check(shovel.GetValue(fire) == boosted && boosted.PieceMass == 5f,
                "reapplying a boost keeps a shovel sized for the larger grate");
            Check(P(fire, "COAL_CAPACITY").Value == 180f && fire.Model.Parameters.MaxCombustionRate == 1.5f
                  && Math.Abs(fire.Model.CoalMass - 78f) < 0.001f && fire.Model.FireOn
                  && Math.Abs(fire.Model.ReferenceZoneMass - initial * 1.2f) < 0.001f,
                "boost follows the maker's capacity, rate and bed depth without adding coal");
            fire.LayBurningBed(171f);
            RearrangedPowerBoost.Written(view, 150f);
            Check(((ShovelDelivery)shovel.GetValue(fire)).PieceMass < boosted.PieceMass,
                "pool restore resizes shovel pieces to the original grate");
            Check(Math.Abs(fire.Model.CoalMass - 150f) < 0.001f && P(fire, "COAL_CAPACITY").Value == 150f
                  && fire.Model.Parameters.MaxCombustionRate == 1.25f && fire.Model.FireOn,
                "pool restore trims only excess coal and restores the original combustion limit");
        }

        private static RealisticFirebox Create(FireboxDefinition def, SimGameParams gameParams)
        {
            var firebox = new RealisticFirebox(def, null);
            firebox.SetGameParams(gameParams);
            return firebox;
        }

        private static Port P(SimComponent component, string portId) =>
            component.GetAllPorts().Single(p => p.id == $"{Id}.{portId}");

        // What one description has that the other lacks, for a failed comparison.
        private static string Difference(string expected, string actual)
        {
            if (expected == actual)
                return "";
            var a = expected.Split('\n');
            var b = actual.Split('\n');
            return " [missing: " + string.Join("; ", a.Except(b)) + "] [extra: " + string.Join("; ", b.Except(a)) + "]";
        }

        private static string Describe(SimComponent component)
        {
            var writeAllowed = typeof(PortReference).GetField("writeAllowed", BindingFlags.Instance | BindingFlags.NonPublic);
            var ports = component.GetAllPorts().Select(p => $"port {p.id} {p.type} {p.valueType} = {p.Value}");
            var references = component.GetAllPortReferences().Select(r => $"ref {r.id} = {r.Value} write {writeAllowed.GetValue(r)}");
            return string.Join("\n", ports.Concat(references).OrderBy(line => line, StringComparer.Ordinal));
        }

        // Every Harmony patch class's target resolves to exactly one method in
        // the game's assemblies, as PatchAll will look it up. One that does
        // not (missing, or ambiguous like Resources.Load(string) against
        // Load<T>(string)) makes PatchAll throw and the whole mod fail to load.
        // The realistic cylinders on the stock engine with the S282's figures,
        // patched as in game, against the same engine with the setting off.
        private static void CheckCylinders(SimGameParams gameParams)
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.Cylinders");
            foreach (var patch in new[] { typeof(CylinderAdmissionPatch), typeof(CylinderMeanTorquePatch), typeof(CylinderPistonForcePatch), typeof(CylinderExhaustPatch) })
                harmony.CreateClassProcessor(patch).Patch();
            var settings = RealisticFiring.Main.Settings;
            try
            {
                // Reverser for a cut-off: the stock notches from 5 % to 90 %.
                float Notch(float cutoff) => (cutoff - 0.05f) / 0.85f;

                var stockStart = RunEngine(gameParams, false, 1f, 10f);
                var realStart = RunEngine(gameParams, true, 1f, 10f);
                Check(realStart.Torque > 0.9f * stockStart.Torque && realStart.Torque < stockStart.Torque,
                    $"in full gear at a walk the realistic cylinders pull nearly the stock torque ({realStart.Torque:F0} against {stockStart.Torque:F0} N·m)");

                var stockQuarter = RunEngine(gameParams, false, Notch(0.25f), 180f);
                var realQuarter = RunEngine(gameParams, true, Notch(0.25f), 180f);
                Check(realQuarter.Torque > 1.3f * stockQuarter.Torque && realQuarter.Exhaust > stockQuarter.Exhaust,
                    $"notched up to 25 % at 3 turns a second they hold their steam ({realQuarter.Torque:F0} against {stockQuarter.Torque:F0} N·m, " +
                    $"exhaust {realQuarter.Exhaust:F1} against {stockQuarter.Exhaust:F1} bar)");

                var realFull = RunEngine(gameParams, true, 1f, 180f);
                Check(realFull.Flow < 6.6f && realFull.Chest < 13f,
                    $"in full gear at speed the throttle's flow limits them through the steam chest ({realFull.Flow:F2} kg/s, chest {realFull.Chest:F1} bar)");

                // A loco left stock keeps the game's own cylinders with the setting on.
                var keptQuarter = RunEngine(gameParams, true, Notch(0.25f), 180f, leftStock: true);
                Check(Math.Abs(keptQuarter.Torque - stockQuarter.Torque) < 0.01f * Math.Abs(stockQuarter.Torque) + 1f,
                    $"a loco left stock keeps the game's cylinders ({keptQuarter.Torque:F0} against the stock {stockQuarter.Torque:F0} N·m)");

                var slow = RunEngine(gameParams, true, Notch(0.5f), 40f);
                var fast = RunEngine(gameParams, true, Notch(0.5f), 70f);
                Check(Math.Abs(slow.Torque - fast.Torque) < 0.15f * fast.Torque,
                    $"each piston's force averages to the mean pressure's torque across the stock's blend ({slow.Torque:F0} at 40 rpm, {fast.Torque:F0} at 70)");
            }
            finally
            {
                settings.RealisticCylinders = true;
                harmony.UnpatchAll(harmony.Id);
            }
        }

        private static void CheckDriftDrag(SimGameParams gameParams)
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.DriftDrag");
            foreach (var patch in new[] { typeof(CylinderAdmissionPatch), typeof(CylinderMeanTorquePatch), typeof(CylinderPistonForcePatch), typeof(CylinderExhaustPatch), typeof(DriftDragPatch) })
                harmony.CreateClassProcessor(patch).Patch();
            try
            {
                float Notch(float cutoff) => (cutoff - 0.05f) / 0.85f;
                float Drift(float reverser, float rpm, DriftState state)
                {
                    DriftDragPatch.Assumed = state;
                    return RunEngine(gameParams, true, reverser, rpm, throttle: 0f).Torque;
                }
                var bare = new DriftState(true, Core.Drifting.ChestVacuum, 0f, false, false);
                var snifting = new DriftState(true, 1f, 0f, true, false);
                var byPass = new DriftState(true, Core.Drifting.ChestVacuum, 0f, false, true);
                var byPassSteam = new DriftState(true, 1.5f, 1f, false, true);
                var hookedUp = Drift(Notch(0.22f), 180f, bare);
                var sniftingHooked = Drift(Notch(0.22f), 180f, snifting);
                var fullGear = Drift(1f, 180f, bare);
                var bypassed = Drift(Notch(0.22f), 180f, byPass);
                var bypassedSteam = Drift(Notch(0.22f), 180f, byPassSteam);
                var slowBypassed = Drift(Notch(0.22f), 100f, byPass);
                var standing = Drift(Notch(0.22f), 0f, bare);
                var none = Drift(Notch(0.22f), 180f, DriftState.NotDrifting);
                Check(hookedUp < -3000f && hookedUp > -6000f && Math.Abs(sniftingHooked - hookedUp) < 0.01f * -hookedUp
                      && fullGear < -400f && fullGear > -1200f && bypassed > 0.4f * hookedUp && bypassed < 0.2f * hookedUp
                      && Math.Abs(bypassedSteam) < 1f && Math.Abs(slowBypassed) < 1f && Math.Abs(standing) < 1f && Math.Abs(none) < 1f,
                    $"drifting with the throttle shut the cylinders brake the engine (Newell 1922): hooked up to 22 % at 3 turns a second {hookedUp:F0} N·m, " +
                    $"{sniftingHooked:F0} with snifting valves, {fullGear:F0} in full gear, {bypassed:F0} with by-pass valves, none with drifting steam " +
                    $"through them ({bypassedSteam:F0}) or slower ({slowBypassed:F0} at 100 rpm), {standing:F0} standing, {none:F0} not drifting");
            }
            finally
            {
                DriftDragPatch.Assumed = null;
                harmony.UnpatchAll(harmony.Id);
            }
        }

        private static void CheckSteamPath(SimGameParams gameParams)
        {
            var harmony = new Harmony("RealisticFiring.AdapterCheck.SteamPath");
            foreach (var patch in new[] { typeof(CylinderAdmissionPatch), typeof(CylinderMeanTorquePatch), typeof(CylinderPistonForcePatch),
                typeof(CylinderExhaustPatch), typeof(SuperheaterTickPatch), typeof(SteamPathChestPatch), typeof(SteamPathSavePatch), typeof(SteamPathLoadPatch) })
                harmony.CreateClassProcessor(patch).Patch();
            var client = Net.ClientCheck;
            try
            {
                Check(!EngineSteamPath.TryFit("LocoS060", 200, 2, out _) && !EngineSteamPath.TryFit("Jk3A", 300, 2.4f, out _)
                      && !EngineSteamPath.TryFit("unknown", 1000, 6, out _),
                    "saturated and unknown engines retain their original throttle path");
                EngineSteamPath.TryFit("em_lms_8f_loc_black", 800, 5, out var black);
                EngineSteamPath.TryFit("em_lms_8f_loc_grey", 800, 5, out var grey);
                Check(black.PipeVolume == grey.PipeVolume && black.ChestVolume == grey.ChestVolume && black.MaxFlow == grey.MaxFlow
                      && black.ChestVolume == 800 && black.PipeVolume == 120,
                    "both 8F liveries keep their maker chest and share the dimensional circuit estimate");
                foreach (var id in new[] { "LocoS282A", "em_lms_8f_loc_black", "em_fowler_4f_44422", "S464-730", "FEF-3", "S484-840A", "A.T.&S.F. 2901-A", "S2102-870" })
                {
                    var cases = new List<(float Throttle, float Cutoff, float Temperature, EngineRun Before, EngineRun After)>();
                    foreach (var cutoff in new[] { 0.25f, 0.5f, 0.9f })
                    foreach (var temperature in new[] { 195f, 350f })
                    foreach (var throttle in new[] { 0.25f, 0.5f, 1f })
                    {
                        var notch = (cutoff - 0.05f) / 0.85f;
                        var before = RunEngine(gameParams, true, notch, 180, livery: id, temperature: temperature, throttle: throttle);
                        var after = RunEngine(gameParams, true, notch, 180, livery: id, storage: true, temperature: temperature, throttle: throttle);
                        cases.Add((throttle, cutoff, temperature, before, after));
                    }
                    foreach (var value in cases)
                    {
                        // Only upstream circuits enlarge the regulated steam
                        // space. Their ripple allowance is specific to this
                        // grid; front-end chests retain the tighter point bound.
                        var peak = cases.Where(c => c.Temperature == value.Temperature).Max(c => Math.Abs(c.Before.Torque));
                        var frontCase = EngineSteamPath.TryFit(id, 1, 1, out var selected)
                            && selected.Regulator == RegulatorLocation.AfterSuperheater;
                        var torqueTolerance = Math.Max(25, frontCase ? Math.Abs(value.Before.Torque) * .01 : peak * .03);
                        Check(Math.Abs(value.After.Torque - value.Before.Torque) < torqueTolerance
                              && Math.Abs(value.After.Intake - value.Before.Intake) <= value.Before.Intake * .01 + .001,
                            $"{id} throttle circuit bounds steady pull and steam use at throttle {value.Throttle:P0}, cutoff {value.Cutoff:P0}, {value.Temperature:F0} C: torque {value.Before.Torque:F0} -> {value.After.Torque:F0}, inlet {value.Before.Intake:F3} -> {value.After.Intake:F3} kg/s (peak {peak:F0})");
                    }
                }
                var definition = new ReciprocatingSteamEngineDefinition { ID = "path", steamChestVolume = 800, throttleMaxFlow = 5, cylinderBore = .47f };
                ReciprocatingSteamEngine Engine(ReciprocatingSteamEngineDefinition input = null)
                {
                    var engine = new ReciprocatingSteamEngine(input ?? definition);
                    engine.SetGameParams(gameParams);
                    engine.intakeTemperature.SetPortReference(new Port("temperature", new PortDefinition(PortType.READONLY_OUT, PortValueType.TEMPERATURE, "OUT"), 300));
                    engine.intakePressure.SetPortReference(new Port("pressure", new PortDefinition(PortType.READONLY_OUT, PortValueType.PRESSURE, "OUT"), 14));
                    engine.throttleControl.SetPortReference(new Port("throttle", new PortDefinition(PortType.READONLY_OUT, PortValueType.CONTROL, "OUT"), 1));
                    return engine;
                }
                EngineSteamPath.TryFit("em_lms_8f_loc_black", 800, 5, out var spec);
                var first = Engine(); var path = EngineSteamPath.Attach(first, spec);
                var mass = AccessTools.Field(typeof(ReciprocatingSteamEngine), "steamChestSteamMass");
                mass.SetValue(first, 5f);
                EngineSteamPath.BeginTick(first);
                Check(path.Active && Math.Abs(path.Model.Mass - 5) < 1e-8 && path.Model.Spec.ChestVolume == first.steamChestVolume
                      && ReferenceEquals(path, EngineSteamPath.Attach(first, spec)),
                    "adopting or reattaching a steam path keeps the native chest and counts its initial inventory only once");
                ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(first.throttleControl)).Value = 0;
                var beforeMass = path.Model.Mass;
                path.Step(1, 0, 0, 0.25f);
                Check(Math.Abs(path.Model.Mass - (beforeMass - 0.25)) < 1e-7 && first.intakeFlowReadOut.Value == 0
                      && first.steamChestPressureReadOut.Value > 1,
                    "a closed throttle supplies stored steam without drawing from the boiler or instantly zeroing chest pressure");
                var saved = first.GetSaveStateData();
                Check(saved.Properties().Any(p => p.Name == "RealisticFiring_SteamPath_v1"), "the stock engine save retains the complete throttle inventory under a separate optional key");
                var loaded = Engine();
                loaded.SetSaveStateData(saved);
                var restored = EngineSteamPath.Attach(loaded, spec);
                EngineSteamPath.BeginTick(loaded);
                Check(Math.Abs(restored.Model.Mass - path.Model.Mass) < 1e-9 && Math.Abs(restored.Model.Heat - path.Model.Heat) < 1e-5,
                    "throttle mass and transported heat restore before model creation without a second boiler charge");
                restored.Model.Reset(1, 200); loaded.SetSaveStateData(saved);
                Check(Math.Abs(restored.Model.Mass - path.Model.Mass) < 1e-9,
                    "throttle inventory also restores after model creation");
                var corrupt = (JObject)saved.DeepClone();
                corrupt["RealisticFiring_SteamPath_v1"]["ChestMass"] = -1;
                loaded.SetSaveStateData(corrupt);
                EngineSteamPath.BeginTick(loaded);
                Check(restored.Model.Mass == 0 && (float)mass.GetValue(loaded) == 0
                      && restored.InletRate == 0 && restored.DeliveredRate == 0,
                    "corrupt saved throttle state clears the previous world's inventory and rates on a reused graph");
                foreach (var bad in new JToken[] { new JValue("invalid"), new JObject { ["PipeVolume"] = "not a number" } })
                {
                    loaded.SetSaveStateData(saved);
                    loaded.SetSaveStateData(new JObject { ["RealisticFiring_SteamPath_v1"] = bad });
                    EngineSteamPath.BeginTick(loaded);
                    Check(restored.Model.Mass == 0, "a malformed throttle save cannot retain the previous world's steam");
                }
                var changedSpec = new SteamPathSpec(RegulatorLocation.BeforeSuperheater, spec.TotalVolume / 2, spec.TotalVolume / 2, spec.MaxFlow);
                var changedEngine = Engine();
                var changed = EngineSteamPath.Attach(changedEngine, changedSpec);
                changedEngine.SetSaveStateData(saved);
                var earlyEngine = Engine(); earlyEngine.SetSaveStateData(saved);
                var earlyChanged = EngineSteamPath.Attach(earlyEngine, changedSpec);
                Check(Math.Abs(changed.Model.Mass - path.Model.Mass) < 1e-9
                      && Math.Abs(changed.Model.Heat - path.Model.Heat) < 1e-5
                      && Math.Abs(earlyChanged.Model.Mass - path.Model.Mass) < 1e-9
                      && Math.Abs(earlyChanged.Model.Heat - path.Model.Heat) < 1e-5,
                    "repartitioning the same saved steam space preserves total mass and heat before or after receiver creation");
                var incompatible = (JObject)saved.DeepClone();
                incompatible["RealisticFiring_SteamPath_v1"]["PipeVolume"] = 0;
                incompatible["RealisticFiring_SteamPath_v1"]["Layout"] = 2;
                incompatible["RealisticFiring_SteamPath_v1"]["ChestVolume"] = 800;
                incompatible["RealisticFiring_SteamPath_v1"]["PipeMass"] = 0;
                incompatible["RealisticFiring_SteamPath_v1"]["PipeHeat"] = 0;
                loaded.SetSaveStateData(saved); loaded.SetSaveStateData(incompatible);
                EngineSteamPath.BeginTick(loaded);
                Check(restored.Model.Mass == 0, "a different saved regulator layout clears stale steam instead of migrating it");
                var invalidSourceEngine = Engine();
                var invalidSourcePath = EngineSteamPath.Attach(invalidSourceEngine, spec);
                var pressurePort = (Port)AccessTools.Field(typeof(PortReference), "port").GetValue(invalidSourceEngine.intakePressure);
                foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, 0.5f })
                {
                    pressurePort.Value = 14;
                    invalidSourcePath.Model.Reset(1, 250);
                    mass.SetValue(invalidSourceEngine, 1f);
                    EngineSteamPath.BeginTick(invalidSourceEngine);
                    invalidSourcePath.Step(0, 0, 0, 0.1f);
                    var initial = invalidSourcePath.Model.Mass;
                    pressurePort.Value = invalid;
                    invalidSourcePath.Step(0.2f, 1, 0.1f, 0.5f);
                    Check(Math.Abs(invalidSourcePath.Model.Mass - (initial - 0.2)) < 1e-6
                          && invalidSourcePath.InletRate == 0 && invalidSourcePath.HeaterRate == 0
                          && Math.Abs(invalidSourcePath.DeliveredRate - 0.4f) < 1e-6
                          && invalidSourceEngine.intakeFlowReadOut.Value == 0,
                        "an invalid inlet supplies no boiler flow while strokes and losses still debit stored steam");
                }
                var bytes = ClientMirror.Capture(null, null, null, null, null, path);
                var replicaEngine = Engine(); var replica = EngineSteamPath.Attach(replicaEngine, spec);
                ClientMirror.Apply(bytes, null, null, null, null, null, throttle: replica);
                Check(replica.Active && Math.Abs(replica.Model.Mass - path.Model.Mass) < 1e-9
                      && replicaEngine.steamChestPressureReadOut.Value == first.steamChestPressureReadOut.Value,
                    "a throttle-only mirror section carries host inventory and chest pressure to a client");
                var mismatched = (byte[])bytes.Clone();
                mismatched[3] ^= 1;
                var mirroredMass = replica.Model.Mass;
                ClientMirror.Apply(mismatched, null, null, null, null, null, throttle: replica);
                Check(replica.Model.Mass == mirroredMass, "a different throttle wire layout is rejected before touching inventory");
                Net.ClientCheck = () => true;
                var replicaMass = replica.Model.Mass;
                replica.Step(20, 20, 10, 1);
                EngineSteamPath.BeginTick(replicaEngine);
                Check(replica.Model.Mass == replicaMass, "a multiplayer client never advances its own throttle receiver");
                Net.ClientCheck = client;
                var beforeOff = path.Model.Mass;
                RealisticFiring.Main.Settings.RealisticCylinders = false;
                EngineSteamPath.BeginTick(first);
                var parked = path.Snapshot();
                Check(!path.Active && Math.Abs((float)mass.GetValue(first) + parked.PipeMass - beforeOff) < 1e-6
                      && Math.Abs(SteamPath.Pressure((float)mass.GetValue(first), first.steamChestVolume) - path.Model.ChestPressure) < 1e-5,
                    "turning cylinders off parks the extra circuit without losing steam or compressing it into the stock chest");
                var parkedSave = first.GetSaveStateData();
                Check(parkedSave["RealisticFiring_SteamPath_v1"] != null, "parked throttle inventory is saved while realistic cylinders are disabled");
                RealisticFiring.Main.Settings.RealisticCylinders = true;
                EngineSteamPath.BeginTick(first);
                Check(Math.Abs(path.Model.Mass - beforeOff) < 1e-6, "reenabling throttle storage adopts the stock inventory without duplicating it");
                var clock = EngineSteamPath.ReadGameClock;
                try
                {
                    var time = 100000.0;
                    EngineSteamPath.ReadGameClock = () => time;
                    var chargeEngine = Engine();
                    var charged = EngineSteamPath.Attach(chargeEngine, spec);
                    EngineSteamPath.BeginTick(chargeEngine);
                    charged.Model.Reset(spec.TotalVolume / SteamPath.VolumePerKg(14), 300);
                    ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(chargeEngine.throttleControl)).Value = 0;
                    EngineSteamPath.BeginTick(chargeEngine, 1);
                    var chargedSave = chargeEngine.GetSaveStateData();
                    ReciprocatingSteamEngine Reload(JObject data)
                    {
                        var receiver = Engine();
                        ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(receiver.throttleControl)).Value = 0;
                        receiver.SetSaveStateData(data);
                        EngineSteamPath.Attach(receiver, spec);
                        EngineSteamPath.BeginTick(receiver);
                        return receiver;
                    }
                    var shortReload = Reload(chargedSave);
                    EngineSteamPath.TryGet(shortReload, out var shortPath);
                    Check(Math.Abs(shortPath.Model.Mass - charged.Model.Mass) < 1e-8
                          && Math.Abs(shortPath.Model.Heat - charged.Model.Heat) < 1e-5,
                        "a charged shut engine resumes its actual mass and heat at the same saved game time");
                    time += 8 * 3600;
                    var skippedReload = Reload(chargedSave);
                    EngineSteamPath.TryGet(skippedReload, out var skippedPath);
                    Check(skippedPath.Model.ChestPressure == 1 && skippedPath.Model.PipePressure == 1,
                        "an eight-hour in-world skip between save and restore cannot resurrect starting steam");
                    EngineSteamPath.BeginTick(chargeEngine, 1800);
                    var idleSave = chargeEngine.GetSaveStateData();
                    // Attempt to put a fresh charge into an aged save. The
                    // persisted closure envelope, not that mass, is authoritative.
                    var idleToken = idleSave["RealisticFiring_SteamPath_v1"];
                    idleToken["PipeMass"] = spec.PipeVolume / SteamPath.VolumePerKg(14);
                    idleToken["ChestMass"] = spec.ChestVolume / SteamPath.VolumePerKg(14);
                    idleToken["PipeHeat"] = idleToken["PipeMass"].Value<double>() * SteamPath.SpecificHeat(300);
                    idleToken["ChestHeat"] = idleToken["ChestMass"].Value<double>() * SteamPath.SpecificHeat(300);
                    var agedReload = Reload(idleSave);
                    EngineSteamPath.TryGet(agedReload, out var agedPath);
                    Check(agedPath.Model.ChestPressure == 1 && agedPath.Model.PipePressure == 1,
                        "an aged save is capped by its bleed-down envelope even if its stored mass is a fresh charge");
                    idleToken["PipeMass"] = 0; idleToken["PipeHeat"] = 0;
                    idleToken["ChestMass"] = spec.TotalVolume / SteamPath.VolumePerKg(14);
                    idleToken["ChestHeat"] = idleToken["ChestMass"].Value<double>() * SteamPath.SpecificHeat(300);
                    var unevenReload = Reload(idleSave);
                    EngineSteamPath.TryGet(unevenReload, out var unevenPath);
                    Check(unevenPath.Model.ChestPressure == 1 && unevenPath.Model.PipePressure == 1,
                        "the saved bleed-down limit applies per node, so concentrating all old steam in the chest cannot restore starting work");
                    var coldEngine = Engine();
                    ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(coldEngine.throttleControl)).Value = 0;
                    ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(coldEngine.intakePressure)).Value = 1;
                    ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(coldEngine.intakeTemperature)).Value = 25;
                    time = 100000;
                    coldEngine.SetSaveStateData(chargedSave);
                    var coldPath = EngineSteamPath.Attach(coldEngine, spec);
                    EngineSteamPath.BeginTick(coldEngine);
                    Check(coldPath.Model.ChestPressure == 1 && coldPath.Model.PipePressure == 1,
                        "a cold loaded boiler condenses stale vapor before the first cylinder admission");
                    foreach (var (volume, bore) in new[] { (200f, .42f), (300f, .65f) })
                    {
                        var saturatedEngine = Engine(new ReciprocatingSteamEngineDefinition {
                            ID = "path", steamChestVolume = volume, throttleMaxFlow = 2, cylinderBore = bore });
                        ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(saturatedEngine.throttleControl)).Value = 0;
                        mass.SetValue(saturatedEngine, (float)(volume / SteamPath.VolumePerKg(14)));
                        EngineSteamPath.AttachSaturated(saturatedEngine);
                        EngineSteamPath.BeginTick(saturatedEngine, 1800);
                        Check(saturatedEngine.steamChestPressureReadOut.Value == 1,
                            $"the {volume:F0} L saturated native chest also loses its idle starting pressure");
                    }
                }
                finally { EngineSteamPath.ReadGameClock = clock; }
                foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    var invalidEngine = Engine();
                    var invalidPath = EngineSteamPath.Attach(invalidEngine, spec);
                    mass.SetValue(invalidEngine, 5f);
                    EngineSteamPath.BeginTick(invalidEngine);
                    RealisticFiring.Main.Settings.RealisticCylinders = false;
                    EngineSteamPath.BeginTick(invalidEngine);
                    var parkedMass = invalidPath.Snapshot().PipeMass;
                    mass.SetValue(invalidEngine, .75f);
                    ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(invalidEngine.intakePressure)).Value = invalid;
                    ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(invalidEngine.intakeTemperature)).Value = invalid;
                    var invalidSaved = invalidEngine.GetSaveStateData();
                    var savedEngine = Engine(); savedEngine.SetSaveStateData(invalidSaved);
                    var savedPath = EngineSteamPath.Attach(savedEngine, spec);
                    var savedState = savedPath.Snapshot();
                    Check(!savedPath.Active && Math.Abs(savedState.PipeMass - parkedMass) < 1e-8
                          && Math.Abs(savedState.ChestMass - .75) < 1e-8
                          && Math.Abs(savedPath.Model.State.ChestHeat - .75 * SteamPath.SpecificHeat(100)) < 1e-5,
                        "saving with invalid inlet temperature retains parked steam and stock chest mass with bounded fallback heat");
                    RealisticFiring.Main.Settings.RealisticCylinders = true;
                    EngineSteamPath.BeginTick(invalidEngine);
                    Check(invalidPath.Active && Math.Abs(invalidPath.Model.Mass - (parkedMass + .75)) < 1e-8
                          && !double.IsNaN(invalidPath.Model.ChestTemperature) && !double.IsInfinity(invalidPath.Model.ChestTemperature),
                        "reenabling with invalid inlet conditions retains parked plus current stock steam instead of stale pre-disable inventory");
                }
                var invalidMassEngine = Engine(); var invalidMassPath = EngineSteamPath.Attach(invalidMassEngine, spec);
                mass.SetValue(invalidMassEngine, 5f); EngineSteamPath.BeginTick(invalidMassEngine);
                RealisticFiring.Main.Settings.RealisticCylinders = false;
                EngineSteamPath.BeginTick(invalidMassEngine);
                var retainedPipe = invalidMassPath.Snapshot().PipeMass;
                mass.SetValue(invalidMassEngine, float.NaN);
                var invalidMassSave = invalidMassEngine.GetSaveStateData();
                var validLoadEngine = Engine(); validLoadEngine.SetSaveStateData(invalidMassSave);
                var validLoad = EngineSteamPath.Attach(validLoadEngine, spec).Snapshot();
                Check(Math.Abs(validLoad.PipeMass - retainedPipe) < 1e-8 && validLoad.ChestMass == 0 && validLoad.ChestHeat == 0,
                    "an invalid stock mass in a parked save cannot discard the valid separately stored circuit");
                RealisticFiring.Main.Settings.RealisticCylinders = true;
                var frontDefinition = new ReciprocatingSteamEngineDefinition { ID = "path", steamChestVolume = 1500, throttleMaxFlow = 10 };
                EngineSteamPath.TryFit("FEF-3", 1500, 10, out var frontFit);
                var frontEngine = Engine(frontDefinition);
                var front = EngineSteamPath.Attach(frontEngine, frontFit);
                ((Port)AccessTools.Field(typeof(PortReference), "port").GetValue(frontEngine.throttleControl)).Value = 0;
                EngineSteamPath.BeginTick(frontEngine); front.Step(0, 0, 0, 2);
                Check(front.Model.PipePressure > 13.99 && front.Model.State.ChestMass == 0 && front.AdmissionMass == 0,
                    "the real front-end binding charges its header behind a shut throttle without phantom cylinder admission");
                front.Model.Reset(frontFit.TotalVolume / SteamPath.VolumePerKg(14), 300);
                var heldHeader = front.Model.State.PipeMass;
                front.Step(1, 0, 0, 100);
                Check(front.Model.State.ChestMass == 0 && Math.Abs(front.Model.State.PipeMass - heldHeader) < 1e-8
                      && front.InletRate == 0 && front.AdmissionMass == 0,
                    "cylinder demand cannot drain a charged front-end header through a closed throttle");
                var legacyFront = new JObject { ["RealisticFiring_SteamPath_v1"] = JObject.FromObject(new SteamPathSnapshot {
                    Active = true, PipeVolume = 0, ChestVolume = 1500, ChestMass = 5,
                    ChestHeat = 5 * SteamPath.SpecificHeat(300), AdmissionPressure = (float)SteamPath.Pressure(5, 1500) }) };
                var legacyFrontEngine = Engine(frontDefinition); legacyFrontEngine.SetSaveStateData(legacyFront);
                var migratedFront = EngineSteamPath.Attach(legacyFrontEngine, frontFit);
                Check(Math.Abs(migratedFront.Model.Mass - 5) < 1e-9
                      && Math.Abs(migratedFront.Model.Heat - 5 * SteamPath.SpecificHeat(300)) < 1e-5,
                    "a legacy front-end save migrates to the separate circuit without free steam or lost heat");
                RealisticFiring.Main.Settings.RealisticCylinders = false;
                EngineSteamPath.BeginTick(legacyFrontEngine);
                var disabledSave = legacyFrontEngine.GetSaveStateData();
                var disabledEngine = Engine(frontDefinition); disabledEngine.SetSaveStateData(disabledSave);
                var disabledFront = EngineSteamPath.Attach(disabledEngine, frontFit);
                Check(!disabledFront.Active && Math.Abs(disabledFront.Snapshot().PipeMass + (float)mass.GetValue(disabledEngine) - 5) < 1e-6,
                    "an inactive saved front-end circuit restores parked and stock-owned steam separately");
                RealisticFiring.Main.Settings.RealisticCylinders = true;
                EngineSteamPath.BeginTick(disabledEngine);
                Check(Math.Abs(disabledFront.Model.Mass - 5) < 1e-6,
                    "re-enabling a restored parked circuit retains its complete saved inventory");
                first.SetSaveStateData(new JObject());
                EngineSteamPath.BeginTick(first);
                Check(path.Model.Mass == 0 && (float)mass.GetValue(first) == 0,
                    "loading an old save into a reused graph cannot retain the previous world's throttle inventory");
            }
            finally
            {
                Net.ClientCheck = client;
                RealisticFiring.Main.Settings.RealisticCylinders = true;
                harmony.UnpatchAll(harmony.Id);
            }
        }

        // The period blower on the game's exhaust, patched as in game: the
        // S060's stock exhaust, then with its fitted blower and natural draft.
        private static void CheckBlower(SimGameParams gameParams)
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.Blower");
            harmony.CreateClassProcessor(typeof(BlowerPatch)).Patch();
            try
            {
                SteamExhaust New(out Port air, out Port steam)
                {
                    var def = new SteamExhaustDefinition { ID = "exhaust", passiveExhaust = 0.2f, entrainmentRatio = 1.95f, maxBlowerFlow = 0.2f, pressureForMaxBlowerFlow = 3f };
                    var exhaust = (SteamExhaust)def.InstantiateImplementation();
                    exhaust.SetGameParams(gameParams);
                    void Wire(PortReferenceDefinition reference, PortValueType type, float value) =>
                        exhaust.GetAllPortReferences().Single(r => r.id == $"{def.ID}.{reference.ID}")
                            .SetPortReference(new Port(reference.ID.ToLowerInvariant(), new PortDefinition(PortType.READONLY_OUT, type, "OUT"), value));
                    Wire(def.exhaustFlow, PortValueType.MASS_RATE, 0f);
                    Wire(def.engineMaxFlowReader, PortValueType.MASS_RATE, 2f);
                    Wire(def.boilerPressure, PortValueType.PRESSURE, 13.4f);
                    Wire(def.blowerControl, PortValueType.CONTROL, 1f);
                    Wire(def.whistleControl, PortValueType.CONTROL, 0f);
                    Wire(def.damperControl, PortValueType.CONTROL, 1f);
                    air = exhaust.GetAllPorts().Single(p => p.id == $"{def.ID}.{def.airFlowReadOut.ID}");
                    steam = exhaust.GetAllPorts().Single(p => p.id == $"{def.ID}.{def.steamConsumptionReadOut.ID}");
                    return exhaust;
                }

                var stock = New(out var stockAir, out var stockSteam);
                stock.Tick(0.02f);
                var fitted = New(out var fittedAir, out var fittedSteam);
                BlowerFit.Fit(fitted, new SteamDraft(0.4f, 0.3f, fitted.entrainmentRatio, 13.4f));
                fitted.Tick(0.02f);
                Check(Math.Abs(stockAir.Value - 0.59f) < 0.01f && Math.Abs(fittedAir.Value - 2.3f) < 0.01f && Math.Abs(fittedSteam.Value - 0.4f) < 0.01f,
                    $"the S060's period blower wide open draws {fittedAir.Value:F2} kg/s of air for {fittedSteam.Value:F2} kg/s of steam " +
                    $"(the game's {stockAir.Value:F2} for {stockSteam.Value:F2})");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        // The rain's water in a tender's coal, kept by the game's coal
        // container: saved beside its stock key and back on load, before or
        // after the store is made; coal loaded at the stage mixes in dry.
        private static void CheckCoalStore(SimGameParams gameParams)
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.CoalStore");
            harmony.CreateClassProcessor(typeof(CoalSavePatch)).Patch();
            harmony.CreateClassProcessor(typeof(CoalLoadPatch)).Patch();
            try
            {
                ResourceContainer NewTender()
                {
                    var tender = (ResourceContainer)new CoalContainerDefinition { ID = "tenderCoal", capacity = 10000f, defaultValue = 5000f }.InstantiateImplementation();
                    tender.SetGameParams(gameParams);
                    return tender;
                }

                var wet = NewTender();
                var store = CoalStore.Create(wet);
                store.Water.Restore(CoalMoisture.Soaked);
                var saved = wet.GetSaveStateData();

                // Loaded before its store is made, as the game loads a car.
                var loaded = NewTender();
                loaded.SetSaveStateData(saved);
                var restored = CoalStore.Create(loaded);

                // Filled from half to full with coal as delivered.
                restored.Step(0.02f, 1f);
                loaded.refillExtIn.ExternalValueUpdate(5000f);
                restored.Step(0.02f, 1f);
                var mixed = (CoalMoisture.Soaked + CoalMoisture.Delivered) / 2f;
                Check(saved.ContainsKey(CoalStore.MoistureKey) && saved.ContainsKey("filled")
                      && Math.Abs(loaded.amountReadOut.Value - 10000f) < 1f && Math.Abs(restored.Moisture - mixed) < 0.002f,
                    $"a tender's wet coal saves its water ({saved.Value<float>(CoalStore.MoistureKey):P0}) beside the stock key, comes back on load, " +
                    $"and mixes with coal loaded at the stage: {restored.Moisture:P1} with the tender filled from half");

                // The Hudson's coal bunker door: shut, an hour's rain leaves the coal as delivered; opened, it soaks.
                var door = new Port("coalbunkedoorControl", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
                var covered = CoalStore.Create(NewTender(), door);
                for (var t = 0f; t < 3600f; t += 1f)
                    covered.Step(1f, 1f);
                var dryUnder = covered.Moisture;
                door.ExternalValueUpdate(1f);
                for (var t = 0f; t < 900f; t += 1f)
                    covered.Step(1f, 1f);
                Check(covered.HasCover && door.id == CoalStore.CoverPorts[0] && Math.Abs(dryUnder - CoalMoisture.Delivered) < 0.001f
                      && covered.Moisture > 0.07f,
                    $"the Hudson's shut coal bunker door keeps the rain off ({dryUnder:P1} after an hour's rain), opened it soaks ({covered.Moisture:P1} in a quarter hour)");

                // The containers of cars gone are let go (a container is never
                // Unity's null; all 200 were kept before, 2026-10-25).
                var abandoned = AbandonedCoal(NewTender, 200);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var kept = abandoned.Count(w => w.IsAlive);
                Check(kept <= 2, $"coal stores let the containers of cars gone go: {kept} of {abandoned.Count} kept after a full collection");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        // Containers given stores, a save's water waiting for some, and then
        // dropped, each known only weakly.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static List<WeakReference> AbandonedCoal(Func<ResourceContainer> make, int count)
        {
            var dropped = new List<WeakReference>();
            for (var i = 0; i < count; i++)
            {
                var container = make();
                if (i % 2 == 0)
                    CoalStore.Create(container).Step(0.02f, 0f);
                else
                    CoalStore.Load(container, new JObject { [CoalStore.MoistureKey] = 0.05f });
                dropped.Add(new WeakReference(container));
            }
            return dropped;
        }

        // A fired engine's safety valves fitted from its prototype, worked by
        // the stock valve: the S060's passing its fitted 3.5 kg/s over its
        // lift, the 8F's lifting at 225 psi, not its maker's 210, each
        // reseating 3 psi under. With failures off a boiler never bursts.
        private static void CheckSafetyValveFit(SimGameParams gameParams)
        {
            var vesselField = typeof(Boiler).GetField("vessel", BindingFlags.Instance | BindingFlags.NonPublic);
            float Field(Boiler boiler, string name) => (float)typeof(Boiler).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(boiler);
            float Mass(Boiler boiler) => ((WaterPressureVessel)vesselField.GetValue(boiler)).mass;

            // Steam the valve lets go in a second from a boiler at <paramref name="pressure"/>.
            float Vented(float makerLift, float pressure, float? fitLift, float fitCapacity, out Boiler boiler)
            {
                var def = new BoilerDefinition
                {
                    ID = "boiler", diameter = 1.7f, length = 5.5f, capacityMultiplier = 0.85f, maxInjectorRate = 5f,
                    safetyValveOpeningPressure = makerLift, safetyValveClosingPressure = makerLift - 1f, safetyValveSlop = 0.1f,
                    maxSafetyValveVentRate = 2f, spawnPressure = pressure, spawnWaterLevel = 6000f,
                };
                boiler = (Boiler)def.InstantiateImplementation();
                boiler.SetGameParams(gameParams);
                if (fitLift.HasValue)
                    SafetyValveFit.Fit(boiler, fitLift.Value, fitCapacity);
                var before = Mass(boiler);
                typeof(Boiler).GetMethod("SimulateSafetyValve", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(boiler, new object[] { 1f });
                return before - Mass(boiler);
            }

            var s060Stock = Vented(15.5f, 15.6f, null, 0f, out _);
            var s060 = Vented(15.5f, 15.6f, 15.5f, 3.5f, out var s060Boiler);
            var lms8fStock = Vented(15.5f, 16f, null, 0f, out _);
            var lms8f = Vented(15.5f, 16f, 16.5f, 5.5f, out var lms8fBoiler);
            Check(Math.Abs(s060 - 3.5f) < 0.01f && Math.Abs(s060Stock - 2f) < 0.01f
                  && Math.Abs(Field(s060Boiler, "safetyValveClosingPressure") - 15.3f) < 1e-4f
                  && lms8f == 0f && Math.Abs(lms8fStock - 2f) < 0.01f
                  && Math.Abs(Field(lms8fBoiler, "safetyValveOpeningPressure") - 16.5f) < 1e-4f
                  && Math.Abs(Field(lms8fBoiler, "safetyValveClosingPressure") - 16.3f) < 1e-4f
                  && float.IsPositiveInfinity(SafetyValveFit.BurstPressure(s060Boiler)),
                $"fitted safety valves: the S060's vents {s060:F2} kg/s over its lift (its maker's {s060Stock:F2}); at 16 bar the 8F's " +
                $"vents {lms8f:F2} kg/s, lifting at {Field(lms8fBoiler, "safetyValveOpeningPressure"):F1} ({SafetyValveFit.Psi(16.5f):F0} psi; its maker's " +
                $"lifts at 15.5 and vents {lms8fStock:F2}), reseating at {Field(lms8fBoiler, "safetyValveClosingPressure"):F1}; no bursting with failures off");
        }

        // The S282's air pump on period steam, patched as in game: pumping
        // flat out it takes its fitted steam, not the game's 1 kg/s, and its
        // exhaust draws the fire through the blast pipe with the blower shut.
        // The S484-840's pump fitted as the UP 4-8-4s' two cross-compounds:
        // their air from 12.5 bar, not the maker's 180 L/s only at 20, into
        // the FEF-1's reservoir, not its 8,000 L.
        private static void CheckAirPump(SimGameParams gameParams)
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.AirPump");
            harmony.CreateClassProcessor(typeof(BlowerPatch)).Patch();
            harmony.CreateClassProcessor(typeof(AirPumpPatch)).Patch();
            try
            {
                SteamCompressor NewPump(out Port steam, SteamCompressorDefinition def = null, float boiler = 14f)
                {
                    def = def ?? new SteamCompressorDefinition { ID = "compressor" };
                    var pump = (SteamCompressor)def.InstantiateImplementation();
                    pump.SetGameParams(gameParams);
                    void Wire(PortReferenceDefinition reference, PortValueType type, float value) =>
                        pump.GetAllPortReferences().Single(r => r.id == $"{def.ID}.{reference.ID}")
                            .SetPortReference(new Port(reference.ID.ToLowerInvariant(), new PortDefinition(PortType.READONLY_OUT, type, "OUT"), value));
                    Wire(def.compressorControl, PortValueType.CONTROL, 1f);
                    Wire(def.steamPressure, PortValueType.PRESSURE, boiler);
                    pump.GetAllPorts().Single(p => p.id == $"{def.ID}.{def.activationSignalExtIn.ID}").ExternalValueUpdate(1f);
                    pump.GetAllPorts().Single(p => p.id == $"{def.ID}.{def.mainResPressureNormalizedExtIn.ID}").ExternalValueUpdate(0.5f);
                    steam = pump.GetAllPorts().Single(p => p.id == $"{def.ID}.{def.steamConsumptionReadOut.ID}");
                    return pump;
                }

                var exhaustDef = new SteamExhaustDefinition { ID = "exhaust", passiveExhaust = 0.6f, entrainmentRatio = 1.95f, maxBlowerFlow = 0.5f, pressureForMaxBlowerFlow = 3f };
                var exhaust = (SteamExhaust)exhaustDef.InstantiateImplementation();
                exhaust.SetGameParams(gameParams);
                void WireExhaust(PortReferenceDefinition reference, PortValueType type, float value) =>
                    exhaust.GetAllPortReferences().Single(r => r.id == $"{exhaustDef.ID}.{reference.ID}")
                        .SetPortReference(new Port(reference.ID.ToLowerInvariant(), new PortDefinition(PortType.READONLY_OUT, type, "OUT"), value));
                WireExhaust(exhaustDef.exhaustFlow, PortValueType.MASS_RATE, 0f);
                WireExhaust(exhaustDef.engineMaxFlowReader, PortValueType.MASS_RATE, 6f);
                WireExhaust(exhaustDef.boilerPressure, PortValueType.PRESSURE, 14f);
                WireExhaust(exhaustDef.blowerControl, PortValueType.CONTROL, 0f);
                WireExhaust(exhaustDef.whistleControl, PortValueType.CONTROL, 0f);
                WireExhaust(exhaustDef.damperControl, PortValueType.CONTROL, 1f);
                var air = exhaust.GetAllPorts().Single(p => p.id == $"{exhaustDef.ID}.{exhaustDef.airFlowReadOut.ID}");

                var stock = NewPump(out var stockSteam);
                var fitted = NewPump(out var fittedSteam);
                var draft = new SteamDraft(0.5f, 0.6f, exhaust.entrainmentRatio, 15f);
                BlowerFit.Fit(exhaust, draft, fitted, AirPump.NineAndHalf.Steam);
                exhaust.Tick(0.02f);
                var idle = air.Value;
                for (var i = 0; i < 1500; i++)
                {
                    stock.Tick(0.02f);
                    fitted.Tick(0.02f);
                }
                exhaust.Tick(0.02f);
                Check(Math.Abs(fittedSteam.Value - 0.18f) < 0.005f && Math.Abs(stockSteam.Value - 1f) < 0.02f && Math.Abs(idle - 0.6f) < 0.01f
                      && Math.Abs(air.Value - (0.6f + 1.95f * 0.18f)) < 0.01f,
                    $"the S282's air pump flat out takes {fittedSteam.Value:F2} kg/s of steam (the game's {stockSteam.Value:F2}) " +
                    $"and draws {air.Value:F2} kg/s of air through the fire with the blower shut ({idle:F2} with it still)");

                SteamCompressorDefinition Big() => new SteamCompressorDefinition
                {
                    ID = "compressor", maxProductionRate = 180f, maxSteamConsumption = 12f, pressureForMaxProduction = 20f,
                    activationPressureThreshold = 7f, mainReservoirVolume = 8000f, smoothTime = 3f,
                };
                var production = new List<string>();
                var fittedRight = true;
                foreach (var boiler in new[] { 8f, 14f })
                {
                    var maker = NewPump(out _, Big(), boiler);
                    var ups = NewPump(out var upsSteam, Big(), boiler);
                    BlowerFit.FitAirPump(ups, AirPump.CrossCompound, 2, 1491f);
                    BlowerFit.Fit(exhaust, draft, ups, 2f * AirPump.CrossCompound.Steam);
                    for (var i = 0; i < 1500; i++)
                    {
                        maker.Tick(0.02f);
                        ups.Tick(0.02f);
                    }
                    var share = Math.Min(1f, (boiler - 1f) / (AirPump.CrossCompound.FullSpeedPressure - 1f));
                    var volume = ups.GetAllPorts().Single(p => p.id == "compressor.MAIN_RES_VOLUME").Value;
                    fittedRight &= Math.Abs(ups.productionRateReadOut.Value - 2f * 61.8f * share) < 0.5f
                                   && Math.Abs(upsSteam.Value - 0.38f * share) < 0.01f && volume == 1491f;
                    production.Add($"at {boiler:F0} bar {ups.productionRateReadOut.Value:F0} L/s into {volume:F0} L, {upsSteam.Value:F2} kg/s of steam " +
                                   $"(the maker's {maker.productionRateReadOut.Value:F0} L/s into 8000 L)");
                }
                Check(fittedRight, "the S484-840's two cross-compound pumps pump " + string.Join("; ", production));

                var prevSettings = RealisticFiring.Main.Settings;
                var prevCareer = Upgrades.Fittings.InCareerOverride;
                try
                {
                    const string guid = "guid-second-air-pump";
                    var s282 = PerLocoUpgradesChecks.MakeCar("LocoS282A", "L-005", guid);
                    Upgrades.Fittings.ClearHost();
                    Upgrades.Fittings.InCareerOverride = true;
                    RealisticFiring.Main.Settings = new Settings { UpgradeScope = UpgradeScope.PerLocomotive };
                    Upgrades.Fittings.LoadLocalForTests(UpgradeMask.None);
                    var one = NewPump(out var oneSteam);
                    BlowerFit.FitAirPump(one, AirPump.NineAndHalf, 1, 1000f);
                    BlowerFit.Fit(exhaust, draft, one, AirPump.NineAndHalf.Steam);
                    BlowerFit.NotePumps(one, AirPump.NineAndHalf, 1, 1, s282);
                    (float Air, float Steam, float Max) Run()
                    {
                        for (var i = 0; i < 1500; i++)
                            one.Tick(0.02f);
                        BlowerFit.TryGetPump(one, out var max);
                        return (one.productionRateReadOut.Value, oneSteam.Value, max);
                    }
                    var unbought = Run();
                    Upgrades.Fittings.LoadLocalForTests(UpgradeMask.None, new[] { new KeyValuePair<string, UpgradeMask>(guid, UpgradeMask.S282SecondAirPump) });
                    var bought = Run();
                    var again = BlowerFit.RefitAirPumps(one, 2);
                    RealisticFiring.Main.Settings.S282SecondAirPump = Upgrades.UpgradeRule.NeverFitted;
                    Upgrades.Fittings.Changed();
                    var never = Run();
                    var line = BlowerFit.RefitAirPumps(one, 2);
                    Check(Math.Abs(unbought.Air - 18.4f) < 0.2f && Math.Abs(unbought.Steam - 0.18f) < 0.005f
                          && Math.Abs(bought.Air - 36.8f) < 0.3f && Math.Abs(bought.Steam - 0.36f) < 0.01f && Math.Abs(bought.Max - 0.36f) < 1e-4f
                          && again == null && Math.Abs(never.Air - 18.4f) < 0.2f && Math.Abs(never.Max - 0.18f) < 1e-4f
                          && line == "two air pumps: 36.8 bar·L/s of air for 0.36 kg/s of steam"
                          && BlowerFit.TakesSecondAirPump("LocoS282A") && !BlowerFit.TakesSecondAirPump("LocoS060") && !BlowerFit.TakesSecondAirPump("LocoS282B"),
                        $"the S282's second air pump, bought, pumps {bought.Air:F1} L/s for {bought.Steam:F2} kg/s of steam " +
                        $"({unbought.Air:F1} for {unbought.Steam:F2} with one), and {never.Air:F1} set never fitted; refit: '{line}'");

                    RealisticFiring.Main.Settings.S282SecondAirPump = Upgrades.UpgradeRule.BuyInCareer;
                    Upgrades.Fittings.LoadLocalForTests(UpgradeMask.None, new[] { new KeyValuePair<string, UpgradeMask>(guid, UpgradeMask.S282SecondAirPump) });
                    BlowerFit.NotePumps(one, AirPump.NineAndHalf, 1, 2f, s282);
                    var open = Run();
                    RealisticFiring.Main.Settings.S282SecondAirPump = Upgrades.UpgradeRule.NeverFitted;
                    Upgrades.Fittings.Changed();
                    var off = Run();
                    RealisticFiring.Main.Settings.S282SecondAirPump = Upgrades.UpgradeRule.BuyInCareer;
                    Upgrades.Fittings.Changed();
                    var refitted = Run();
                    var mod = typeof(BlowerFit).Assembly;
                    var valveGone = mod.GetType("RealisticFiring.Patches.AirPumpValvePatch") == null
                                    && mod.GetType("RealisticFiring.Visuals.S282AirPumpValve") == null
                                    && typeof(BlowerFit).GetField("SecondPumpValve", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) == null;
                    Check(valveGone && Math.Abs(open.Air - 36.8f) < 0.3f && Math.Abs(open.Max - 0.36f) < 1e-4f
                          && Math.Abs(off.Air - 18.4f) < 0.2f && Math.Abs(off.Max - 0.18f) < 1e-4f
                          && Math.Abs(refitted.Air - 36.8f) < 0.3f && Math.Abs(refitted.Max - 0.36f) < 1e-4f,
                        $"the S282's second air pump has no valve of its own and runs on the stock pump's: fitted {open.Air:F1} L/s, " +
                        $"taken off {off.Air:F1}, fitted again {refitted.Air:F1}");
                }
                finally
                {
                    Upgrades.Fittings.ClearLocalForTests();
                    Upgrades.Fittings.InCareerOverride = prevCareer;
                    RealisticFiring.Main.Settings = prevSettings;
                }
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        private struct EngineRun
        {
            public float Torque;
            public float Exhaust;
            public float Chest;
            public float Flow;
            public float Intake;
        }

        // The S282's engine at a steady crank speed and full throttle on 14 bar
        // of saturated steam for 20 s; its torque averaged over the last 4 s.
        private static EngineRun RunEngine(SimGameParams gameParams, bool realistic, float reverser, float rpm, bool leftStock = false,
            string livery = null, bool storage = false, float temperature = 195f, float throttle = 1f)
        {
            RealisticFiring.Main.Settings.RealisticCylinders = realistic;
            var def = new ReciprocatingSteamEngineDefinition
            {
                ID = "steamEngine",
                numCylinders = 2,
                cylinderBore = 0.61f,
                pistonStroke = 0.711f,
                minCutoff = 0.05f,
                maxCutoff = 0.9f,
                throttleMaxFlow = 6f,
                steamChestVolume = 1000f,
            };
            if (livery != null)
            {
                // The baseline values read from the installed definitions on October 30.
                switch (livery)
                {
                    case "em_lms_8f_loc_black": def.cylinderBore = 0.47f; def.pistonStroke = 0.711f; def.steamChestVolume = 800; def.throttleMaxFlow = 5; break;
                    // The LMS 4F 1.1.1's, read from its bundle 2026-11-15.
                    case "em_fowler_4f_44422": def.cylinderBore = 0.508f; def.pistonStroke = 0.66f; def.steamChestVolume = 400; def.throttleMaxFlow = 3; break;
                    case "S464-730": def.cylinderBore = 0.696f; def.pistonStroke = 0.813f; def.steamChestVolume = 1500; def.throttleMaxFlow = 15; break;
                    case "FEF-3": def.cylinderBore = 0.655f; def.pistonStroke = 0.833f; def.steamChestVolume = 1500; def.throttleMaxFlow = 10; break;
                    case "S484-840A": def.cylinderBore = 0.645f; def.pistonStroke = 0.823f; def.steamChestVolume = 1400; def.throttleMaxFlow = 20; break;
                    case "A.T.&S.F. 2901-A": def.cylinderBore = 0.715f; def.pistonStroke = 0.82f; def.steamChestVolume = 1200; def.throttleMaxFlow = 10; break;
                    case "S2102-870": def.cylinderBore = 0.65f; def.pistonStroke = 0.8f; def.steamChestVolume = 1200; def.throttleMaxFlow = 9; break;
                }
            }
            var engine = new ReciprocatingSteamEngine(def);
            engine.SetGameParams(gameParams);
            if (storage && EngineSteamPath.TryFit(livery ?? "LocoS282A", def.steamChestVolume, def.throttleMaxFlow, out var fit))
                EngineSteamPath.Attach(engine, fit);
            if (leftStock)
                LeftStock.Keep(engine);
            void Wire(PortReferenceDefinition reference, PortValueType type, float value) =>
                engine.GetAllPortReferences().Single(r => r.id == $"{def.ID}.{reference.ID}")
                    .SetPortReference(new Port(reference.ID.ToLowerInvariant(), new PortDefinition(PortType.READONLY_OUT, type, "OUT"), value));
            Wire(def.throttleControl, PortValueType.CONTROL, throttle);
            Wire(def.reverserControl, PortValueType.CONTROL, reverser);
            Wire(def.cylinderCockControl, PortValueType.CONTROL, 0f);
            Wire(def.intakePressure, PortValueType.PRESSURE, 14f);
            Wire(def.intakeTemperature, PortValueType.TEMPERATURE, temperature);
            Wire(def.intakeQuality, PortValueType.GENERIC, 1f);
            Wire(def.crankRpm, PortValueType.RPM, rpm);
            Wire(def.lubricationNormalized, PortValueType.OIL, 1f);
            Port Out(PortDefinition port) => engine.GetAllPorts().Single(p => p.id == $"{def.ID}.{port.ID}");
            var torque = Out(def.torqueOut);
            var sum = 0.0;
            var intakeSum = 0.0;
            var samples = 0;
            for (var t = 0f; t < 20f; t += 0.02f)
            {
                engine.Tick(0.02f);
                if (t >= 16f)
                {
                    sum += torque.Value;
                    intakeSum += engine.intakeFlowReadOut.Value;
                    samples++;
                }
            }
            return new EngineRun
            {
                Torque = (float)(sum / samples),
                Exhaust = Out(def.exhaustPressureReadOut).Value,
                Chest = Out(def.steamChestPressureReadOut).Value,
                Flow = Out(def.exhaustFlowReadOut).Value,
                Intake = (float)(intakeSum / samples),
            };
        }

        // ControlSteps reaches a live lever's and valve's notches by name.
        private static void CheckControlSteps()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var missing = new System.Collections.Generic.List<string>();
            void Field(Type type, string name)
            {
                if (HarmonyLib.AccessTools.Field(type, name) == null)
                    missing.Add($"{type.Name}.{name}");
            }
            Field(typeof(DV.CabControls.LeverBase), "spec");
            Field(typeof(DV.CabControls.LeverBase), "steppedJoint");
            Field(typeof(DV.CabControls.RotaryBase), "steppedJoint");
            Field(typeof(DV.CabControls.RotaryBase), "scrollWheelHoverScroll");
            if (typeof(DV.CabControls.RotaryBase).GetProperty("Spec", any) == null)
                missing.Add("RotaryBase.Spec");
            // The specs live in DV.CabControls.Spec, which this check does not reference.
            var lever = HarmonyLib.AccessTools.TypeByName("DV.CabControls.Spec.Lever");
            var rotary = HarmonyLib.AccessTools.TypeByName("DV.CabControls.Spec.Rotary");
            if (lever == null || rotary == null)
                missing.Add("the Lever and Rotary specs");
            else
            {
                Field(lever, "notches");
                Field(lever, "scrollWheelHoverScroll");
                Field(rotary, "notches");
                Field(rotary, "scrollWheelHoverScroll");
            }
            if (typeof(SteppedJoint).GetProperty("SingleNotchAngle", any)?.GetSetMethod(true) == null)
                missing.Add("SteppedJoint.SingleNotchAngle (set)");
            Check(missing.Count == 0, "the members ControlSteps resteps a live control by exist" + (missing.Count > 0 ? $" (not: {string.Join(", ", missing)})" : ""));
        }

        // The fireman's hand on a cab control's port, with a notched lever as
        // the cab's feeder and stepped joint put it back (to tenths), and the
        // player taking it.
        private static void CheckFiremanHand()
        {
            var port = new Port("blower", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            port.ValueUpdatedInternally += v =>
            {
                var notch = (float)Math.Round(v * 10f) / 10f;
                if (notch != v)
                    port.ExternalValueUpdate(notch);
            };
            var moves = 0;
            port.ValueUpdatedInternally += _ => moves++;
            var hand = new FiremanHand("blower", port, 0.5f);
            var t = 0f;
            void Run(float want, float seconds)
            {
                for (var end = t + seconds; t < end; t += 0.02f)
                    hand.Work(want, t);
            }

            Run(0.37f, 2f);
            var travelled = moves;
            Run(0.37f, 10f);
            Check(port.Value == 0.4f && !hand.Yielded(t) && travelled >= 3 && moves - travelled <= 4,
                $"he moves a notched lever at his pace ({travelled} moves on the way) and takes the notch it settles on " +
                $"without fighting it ({moves - travelled} moves in the next 10 s)");
            port.ExternalValueUpdate(0.8f);
            Run(0.37f, 1f);
            Check(hand.Yielded(t) && port.Value == 0.8f, "a lever the player moves is theirs");
            Run(0.37f, FiremanHand.YieldTime);
            Check(!hand.Yielded(t) && port.Value == 0.4f, "after a minute he takes it back");

            var smooth = new Port("injector", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var dragged = new FiremanHand("injector", smooth, 1.2f);
            for (t = 0f; t < 3f; t += 0.02f)
                dragged.Work(0.5f, t);
            // The player eases it open a little at a time, slower than he would notice tick by tick.
            for (var i = 0; i < 100; i++, t += 0.02f)
            {
                smooth.ExternalValueUpdate(smooth.Value + 0.002f);
                dragged.Work(0.5f, t);
            }
            Check(dragged.Yielded(t) && smooth.Value > 0.6f, $"a slow drag is the player's too (left at {smooth.Value:F2})");
            dragged.Release();
            for (var end = t + 1f; t < end; t += 0.02f)
                dragged.Work(0.5f, t);
            Check(!dragged.Yielded(t) && smooth.Value == 0.5f, "a new order gives it back to him at once");

            var doorPort = new Port("fireboxDoor", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"));
            var door = new FiremanHand("door", doorPort, 3f);
            var halfway = 0f;
            for (t = 0f; t < 1f; t += 0.02f)
            {
                door.Work(1f, t);
                if (t <= 0.17f)
                    halfway = doorPort.Value;
            }
            Check(halfway > 0.2f && halfway < 0.8f && doorPort.Value == 1f,
                $"he swings the door open over a third of a second, not in a jump ({halfway:F2} open at 0.17 s)");
        }

        // SandOnShovelPatch dresses the shovel's load lumps as sand.
        private static void CheckShovelLoads()
        {
            var field = HarmonyLib.AccessTools.Field(typeof(ShovelNonPhysicalCoal), "loadedCoalVisuals");
            Check(field != null && field.FieldType.FullName == "UnityEngine.GameObject[]",
                "the shovel keeps its load lumps in 'loadedCoalVisuals', which a load of flue sand dresses as sand");
        }

        // The mod applies its patches a class at a time: one that fails (here
        // a target that is not there) is named, and the next still applies
        // (a player's report with Remote Dispatch, 2026-10-17: PatchAll had
        // stopped at a failure, leaving the shovel's fixes unpatched).
        private static void CheckPatchEachClass()
        {
            const string id = "RealisticFiring.AdapterCheck.PatchEach";
            var harmony = new HarmonyLib.Harmony(id);
            var errors = new System.Collections.Generic.List<string>();
            var failed = RealisticFiring.Main.PatchEachClass(harmony, new[] { typeof(BrokenProbePatch), typeof(GoodProbePatch) }, errors.Add);
            var patched = PatchProbe.Target() == 2;
            harmony.UnpatchAll(id);
            Check(failed.Count == 1 && failed[0] == typeof(BrokenProbePatch).FullName && errors.Count == 1 && patched,
                "patches apply a class at a time: one that fails is named in the log and the next still applies");

            // Only classes with a Harmony attribute go to Harmony: the same classes its own reading finds patches in,
            // so none is lost, and the plain components it threw on under 2.4.3 (a player's log, 2026-12-09) stay out.
            var all = HarmonyLib.AccessTools.GetTypesFromAssembly(typeof(RealisticFiring.Main).Assembly);
            var filtered = all.Where(t => t.IsDefined(typeof(HarmonyLib.HarmonyAttribute), false)).ToList();
            var harmonys = all.Where(t => { var a = HarmonyLib.HarmonyMethodExtensions.GetFromType(t); return a != null && a.Count > 0; }).ToList();
            var differ = filtered.Except(harmonys).Concat(harmonys.Except(filtered)).Select(t => t.FullName).ToList();
            Check(differ.Count == 0 && filtered.Count > 50 && !filtered.Any(t => t.Name == "ChimneyPlume" || t.Name == "SteamVents"),
                $"patching passes Harmony the {filtered.Count} classes it finds patches in, and not the plume's components" +
                (differ.Count > 0 ? $" (differ: {string.Join(", ", differ)})" : ""));
        }

        // The realistic fires fed to Realistic Stack Effects: every field of
        // the plume's reading crosses into its contract's intact, and API v3
        // stack geometry hints forward from built-in profiles and maker fits.
        private static void CheckStackEffectsFeed()
        {
            var fire = new MarkedFire();
            var reading = default(RealisticStackEffects.Api.StackFireReading);
            new RealisticFiring.StackEffects.Source(fire).Read(0.02f, null, ref reading);
            var fields = typeof(StackReading).GetFields(BindingFlags.Instance | BindingFlags.Public);
            var lost = fields.Where(f =>
            {
                var other = typeof(RealisticStackEffects.Api.StackFireReading).GetField(f.Name);
                return other == null || !Equals(other.GetValue(reading), MarkedFire.Value(f.Name, f.FieldType));
            }).Select(f => f.Name).ToList();
            Check(lost.Count == 0, $"the realistic fires reach Realistic Stack Effects intact, {fields.Length} fields" +
                                   (lost.Count > 0 ? $" (lost: {string.Join(", ", lost)})" : ""));

            Check(RealisticStackEffects.Api.StackSources.ApiVersion == 4,
                $"Realistic Stack Effects contract is at API version {RealisticStackEffects.Api.StackSources.ApiVersion} (v3 geometry hints, v4 stack places)");
            var addEmitters = typeof(RealisticFiring.StackEffects.Integration).GetMethod("AddEmitters", BindingFlags.Static | BindingFlags.NonPublic);
            Check(addEmitters != null && (addEmitters.MethodImplementationFlags & MethodImplAttributes.NoInlining) != 0,
                "AddEmitters, the only method naming the v4 stack places, is NoInlining so Realistic Firing stays compatible with Realistic Stack Effects v3");

            var linkGeom = typeof(RealisticFiring.StackEffects.Integration).GetMethod("LinkStackGeometry", BindingFlags.Static | BindingFlags.NonPublic);
            Check(linkGeom != null && (linkGeom.MethodImplementationFlags & MethodImplAttributes.NoInlining) != 0,
                "LinkStackGeometry is marked NoInlining so Realistic Firing stays backwards-compatible with Realistic Stack Effects v1/v2");

            // A type's fields must load against an older Realistic Stack Effects: with 1.2.2 (v2) the game's console
            // failed scanning this assembly (job 3117) because a hidden method-group cache class held a
            // Func<TrainCar, StackGeometry?>. Only methods may name the v3 types, behind the version check.
            bool NamesV3(Type t) => t != null && (t == typeof(RealisticStackEffects.Api.StackGeometry)
                || (t.IsGenericType && t.GetGenericArguments().Any(NamesV3)) || (t.HasElementType && NamesV3(t.GetElementType())));
            var v3Fields = typeof(RealisticFiring.StackEffects.Integration).Assembly.GetTypes()
                .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(f => NamesV3(f.FieldType)).Select(f => $"{t.Name}.{f.Name}"))
                .ToList();
            Check(v3Fields.Count == 0,
                "no type in RealisticFiring.StackEffects holds a v3 Realistic Stack Effects type in a field, so its types load against v1/v2" +
                (v3Fields.Count > 0 ? $" (found: {string.Join(", ", v3Fields)})" : ""));

            TrainCar MakeCar(string liveryId, string carTypeId)
            {
                var cachedPtr = AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr");
                var carType = (DV.ThingTypes.TrainCarType_v2)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.ThingTypes.TrainCarType_v2));
                cachedPtr.SetValue(carType, new IntPtr(1));
                carType.id = carTypeId;
                var livery = (DV.ThingTypes.TrainCarLivery)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.ThingTypes.TrainCarLivery));
                cachedPtr.SetValue(livery, new IntPtr(1));
                livery.id = liveryId;
                livery.parentType = carType;
                var car = (TrainCar)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TrainCar));
                cachedPtr.SetValue(car, new IntPtr(1));
                car.carLivery = livery;
                return car;
            }

            var s484 = MakeCar("S484-840A", "S484-840");
            var s282 = MakeCar("LocoS282A", "LocoS282");
            var excluded = MakeCar("S484-841A", "S484-841A");

            var s484Geom = RealisticFiring.StackEffects.Integration.GeometryFor(s484);
            var s282Geom = RealisticFiring.StackEffects.Integration.GeometryFor(s282);
            var excludedGeom = RealisticFiring.StackEffects.Integration.GeometryFor(excluded);
            Check(s484Geom.HasValue && Math.Abs(s484Geom.Value.LipHeight.GetValueOrDefault() - 0.37f) < 1e-4f
                  && !s484Geom.Value.BoreRadius.HasValue && !s484Geom.Value.OutsideRadius.HasValue
                  && !s282Geom.HasValue && !excludedGeom.HasValue,
                "API v3 geometry provider forwards S484-840A's 0.37 m stack lip and returns null for unhinted or excluded locos");

            // Custom maker-fit stack geometry forwards through Integration.GeometryFor too.
            var tempRoot = Path.Combine(Path.GetTempPath(), "rf-stack-geom-" + Guid.NewGuid().ToString("N"));
            try
            {
                var fitsDir = Path.Combine(tempRoot, "Mods", "RealisticFiring", "Fits");
                Directory.CreateDirectory(fitsDir);
                File.WriteAllText(Path.Combine(fitsDir, "stack-hint.json"), @"{
  ""schemaVersion"": 1,
  ""liveries"": [""CustomStackHint462""],
  ""stack"": { ""lipHeightM"": 0.46, ""boreRadiusM"": 0.21, ""outsideRadiusM"": 0.29 }
}");
                Sim.MakerFitRegistry.LoadFromModDirectory(Path.Combine(tempRoot, "Mods", "RealisticFiring"));
                var customCar = MakeCar("CustomStackHint462", "CustomStackHint462Type");
                var customGeom = RealisticFiring.StackEffects.Integration.GeometryFor(customCar);
                Check(customGeom.HasValue
                      && Math.Abs(customGeom.Value.LipHeight.GetValueOrDefault() - 0.46f) < 1e-4f
                      && Math.Abs(customGeom.Value.BoreRadius.GetValueOrDefault() - 0.21f) < 1e-4f
                      && Math.Abs(customGeom.Value.OutsideRadius.GetValueOrDefault() - 0.29f) < 1e-4f,
                    "API v3 geometry provider forwards custom maker-fit stack geometry hints");
            }
            finally
            {
                Sim.MakerFitRegistry.Reset();
                if (Directory.Exists(tempRoot))
                {
                    try { Directory.Delete(tempRoot, recursive: true); } catch { }
                }
            }
        }

        private static void CheckPlumeReinitialization()
        {
            var type = typeof(ChimneyPlume);
            var bind = AccessTools.Method(type, "BindInputs");
            Check(bind != null, "a repeated plume setup rebinds the sim inputs separately from creating its effects");
            if (bind == null)
                return;
            var binding = PatchProcessor.GetOriginalInstructions(bind);
            var written = binding.Where(i => i.opcode == System.Reflection.Emit.OpCodes.Stfld)
                .Select(i => (i.operand as FieldInfo)?.Name).ToList();
            Check(new[] { "fire", "engines", "enginePorts", "pendingBeatCount", "totalFlow", "exhaustSim", "boilerBroken", "hasLastPosition" }.All(written.Contains)
                  && !written.Any(n => new[] { "smoke", "sootCore", "jet", "heat", "effectsRoot", "volume" }.Contains(n)),
                "a plume rebind replaces the fire, every engine's beat phase and every sim port without replacing its effects");
            var instructions = PatchProcessor.GetOriginalInstructions(AccessTools.Method(type, "Attach"));
            int ComponentCall(string name) => instructions.FindIndex(i => i.operand is MethodInfo m && m.Name == name
                && m.IsGenericMethod && m.GetGenericArguments().Contains(type));
            var get = ComponentCall("GetComponent");
            var add = ComponentCall("AddComponent");
            Check(get >= 0 && add > get && instructions.Skip(get).Take(add - get).Any(i => i.opcode == System.Reflection.Emit.OpCodes.Ret),
                "plume attachment checks and returns its existing driver before another component or FX clone can be created");

            var onCar = type.GetField("OnCar", BindingFlags.Static | BindingFlags.NonPublic);
            var onCarArgs = onCar != null && onCar.FieldType.IsGenericType
                && onCar.FieldType.GetGenericTypeDefinition() == typeof(System.Runtime.CompilerServices.ConditionalWeakTable<,>)
                ? onCar.FieldType.GetGenericArguments() : new Type[0];
            Check(onCarArgs.Length == 2 && onCarArgs[0] == typeof(TrainCar)
                  && onCarArgs[1].IsGenericType && onCarArgs[1].Name == "CarPlumes`1"
                  && onCarArgs[1].GetGenericArguments().SequenceEqual(new[] { type }),
                "ChimneyPlume tracks every stack per car via CarPlumes<ChimneyPlume> for multi-stack locomotives");
            var attachVentsCalls = PatchProcessor.GetOriginalInstructions(AccessTools.Method(type, "AttachVents"))
                .Select(i => i.operand as MethodInfo).Where(m => m != null).ToList();
            var canOwnIndex = attachVentsCalls.FindIndex(m => m.Name == "CanOwnVents");
            var createIndex = attachVentsCalls.FindIndex(m => m.DeclaringType == typeof(SteamVents) && m.Name == nameof(SteamVents.Create));
            Check(canOwnIndex >= 0 && createIndex > canOwnIndex,
                "only one active stack per car creates SteamVents (CanOwnVents guards SteamVents.Create)");
            var describeOilCalls = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(FireController), "DescribeOil"))
                .Select(i => i.operand as MethodInfo).Where(m => m != null).ToList();
            Check(describeOilCalls.Any(m => m.DeclaringType == type && m.Name == nameof(ChimneyPlume.TryGetMaxPlumeTop)),
                "oil fire status reads the tallest active plume top across all stacks on the car");
        }

        // A fire that sets each field of the plume's reading to its own value.
        private sealed class MarkedFire : IStackFire
        {
            public bool Tended => true;

            public void Read(float dt, LocoSim.Implementations.SteamExhaust exhaust, ref StackReading reading)
            {
                object boxed = reading;
                foreach (var field in typeof(StackReading).GetFields(BindingFlags.Instance | BindingFlags.Public))
                    field.SetValue(boxed, Value(field.Name, field.FieldType));
                reading = (StackReading)boxed;
            }

            public static object Value(string name, Type type) =>
                type == typeof(bool) ? (object)true : 1f + Math.Abs(name.GetHashCode() % 1000) / 7f;
        }

        // A paid engine with its fire kept in stands unbilled for a while, as the
        // stock payment (which puts the fire out) bills nothing after it.
        private static void CheckServiceGrace()
        {
            const float until = 100f + Patches.ServiceGrace.Seconds;
            Check(Patches.ServiceGrace.Holds(100f, until, 0f) && Patches.ServiceGrace.Holds(until - 1f, until, -0.4f)
                  && !Patches.ServiceGrace.Holds(until, until, 0f) && !Patches.ServiceGrace.Holds(150f, until, 1f)
                  && Patches.ServiceGrace.Seconds >= 120f && Patches.ServiceGrace.Seconds <= 300f,
                $"a paid engine with its fire in stands unbilled for {Patches.ServiceGrace.Seconds:F0} s, ending when it moves off or the time is up");
            Check(Patches.ServiceGrace.Held(DV.ThingTypes.ResourceType.Coal) && Patches.ServiceGrace.Held(DV.ThingTypes.ResourceType.Water)
                  && Patches.ServiceGrace.Held(DV.ThingTypes.ResourceType.Fuel)
                  && !Patches.ServiceGrace.Held(DV.ThingTypes.ResourceType.Oil) && !Patches.ServiceGrace.Held(DV.ThingTypes.ResourceType.Sand)
                  && !Patches.ServiceGrace.Held(DV.ThingTypes.ResourceType.MechanicalPowertrain_DMG)
                  && !Patches.ServiceGrace.Held(DV.ThingTypes.ResourceType.EnvironmentDamageCoal),
                "while it stands paid, the coal, water, and oil fuel its fire draws are not owed; oil, sand, and damage still are");
        }

        private static void CheckSniftingValves()
        {
            var settings = new Settings();
            var screens = new[] { Upgrades.UpgradesScreen.Snifting, Upgrades.UpgradesScreen.DriftingValve, Upgrades.UpgradesScreen.ByPass };
            Check(Sim.DriftingFittings.Upgradable("LocoS282A") && Sim.DriftingFittings.Upgradable("LocoS060")
                  && !Sim.DriftingFittings.Upgradable("LocoS282B") && !Sim.DriftingFittings.Upgradable("LocoS484-840") && !Sim.DriftingFittings.Upgradable(null)
                  && Sim.DriftingFittings.CanHaveValve("LocoS282A") && Sim.DriftingFittings.CanHaveValve("LocoS060")
                  && settings.SniftingValves == Upgrades.UpgradeRule.BuyInCareer && settings.DriftingValve == Upgrades.UpgradeRule.BuyInCareer
                  && settings.ByPassValves == Upgrades.UpgradeRule.BuyInCareer
                  && screens.All(s => s.Engines == "every S282 and S060")
                  && Upgrades.UpgradesScreen.Snifting.Price == 8_000 && Upgrades.UpgradesScreen.DriftingValve.Price == 6_000
                  && Upgrades.UpgradesScreen.ByPass.Price == 12_000
                  && Sim.DriftingFittings.MayHave("A.T.&S.F. 2901-A") && Sim.DriftingFittings.MayHave("S2102-720") && Sim.DriftingFittings.MayHave("S2102-870")
                  && !Sim.DriftingFittings.MayHave("FEF-3") && !Sim.DriftingFittings.MayHave("S484-840A")
                  && Sim.DriftingFittings.MayHave("em_lms_8f_loc_black") && Sim.DriftingFittings.MayHave("em_fowler_4f_4027")
                  && !Sim.DriftingFittings.MayHave("S464-730") && !Sim.DriftingFittings.MayHave("Jk3A") && !Sim.DriftingFittings.MayHave("S260N-580A")
                  && !Sim.DriftingFittings.CanHaveValve("A.T.&S.F. 2901-A") && !Sim.DriftingFittings.CanHaveValve("em_lms_8f_loc_black"),
                "snifting valves ($8,000), a drifting valve ($6,000), and by-pass valves ($12,000) are sold for every S282 and S060, bought in a career by default; " +
                "the S282 and S060 carry the drifting valve's control; the 2901, BR95, and QJ their prototypes' by-pass valves, the 8F and 4F their snifting valves, the J-3a, FEF-3, S484-840, JK3, and narrow-gauge engines none");
        }

        private static void CheckAutoFireDoor()
        {
            var screen = Upgrades.UpgradesScreen.AutoFireDoor;
            Check(new Settings().AutomaticFireDoor == Upgrades.UpgradeRule.BuyInCareer
                  && screen.Price == 10_000 && screen.Engines == "every S282 and S060",
                "the automatic fire door ($10,000) is sold for the S282 and S060, bought in a career by default");
            Check(Sim.AutoFireDoorFit.Prototype.Count == 4
                  && Sim.AutoFireDoorFit.Prototype.All(Sim.FireboxRegistry.SupportedLiveries.Contains)
                  && !Sim.AutoFireDoorFit.Prototype.Contains("LocoS282A") && !Sim.AutoFireDoorFit.Prototype.Contains("LocoS060"),
                "the car packs' engines with an automatic fire door as built are all fired by the mod, and none is a stock engine");
            Check(HarmonyLib.AccessTools.PropertyGetter(typeof(LocomotionInputNonVr), nameof(LocomotionInputNonVr.JumpRequested)) != null
                  && ShovelNonPhysicalCoal.REQUIRED_DOOR_OPENED_PERCENTAGE_NON_VR == Core.AutoFireDoor.ShovelOpening,
                "the jump key can be taken from the game's walking input, and the automatic fire door opens as far as the game's shovel wants");
        }

        private static void CheckPatchTargets()
        {
            var patches = typeof(RealisticFiring.Main).Assembly.GetTypes()
                .Where(t => t.GetCustomAttributes(typeof(HarmonyLib.HarmonyPatch), true).Length > 0)
                .ToList();
            var bad = new System.Collections.Generic.List<string>();
            foreach (var type in patches)
            {
                try
                {
                    // As Harmony does, skip a patch whose Prepare says no (one for a mod that is not loaded).
                    var prepare = HarmonyLib.AccessTools.DeclaredMethod(type, "Prepare");
                    if (prepare != null && prepare.GetParameters().Length == 0 && !(bool)prepare.Invoke(null, null))
                        continue;
                    var targetMethods = HarmonyLib.AccessTools.DeclaredMethod(type, "TargetMethods");
                    if (targetMethods != null)
                    {
                        var originals = ((System.Collections.Generic.IEnumerable<MethodBase>)targetMethods.Invoke(null, null)).ToList();
                        if (originals.Count == 0 || originals.Any(m => m == null))
                            bad.Add($"{type.Name}: missing target methods");
                        continue;
                    }
                    var targetMethod = HarmonyLib.AccessTools.DeclaredMethod(type, "TargetMethod");
                    if (targetMethod != null)
                    {
                        if (targetMethod.Invoke(null, null) == null)
                            bad.Add($"{type.Name}: no target");
                        continue;
                    }
                    // The class's attributes, merged with each patch method's
                    // own where it names its target, as PatchAll does.
                    var classInfo = HarmonyLib.HarmonyMethodExtensions.GetFromType(type);
                    var methodInfos = type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Select(m => HarmonyLib.HarmonyMethodExtensions.GetFromMethod(m))
                        .Where(list => list.Count > 0)
                        .ToList();
                    var targets = methodInfos.Count > 0
                        ? methodInfos.Select(list => HarmonyLib.HarmonyMethod.Merge(classInfo.Concat(list).ToList())).ToList()
                        : new System.Collections.Generic.List<HarmonyLib.HarmonyMethod> { HarmonyLib.HarmonyMethod.Merge(classInfo) };
                    foreach (var info in targets)
                    {
                        var original = info.methodType == HarmonyLib.MethodType.Constructor
                            ? (MethodBase)HarmonyLib.AccessTools.DeclaredConstructor(info.declaringType, info.argumentTypes)
                            : info.methodType == HarmonyLib.MethodType.Getter
                            ? HarmonyLib.AccessTools.PropertyGetter(info.declaringType, info.methodName)
                            : info.methodType == HarmonyLib.MethodType.Setter
                            ? HarmonyLib.AccessTools.PropertySetter(info.declaringType, info.methodName)
                            : HarmonyLib.AccessTools.DeclaredMethod(info.declaringType, info.methodName, info.argumentTypes);
                        if (original == null)
                            bad.Add($"{type.Name}: no target for {info.methodName ?? "(unnamed)"}");
                    }
                }
                catch (Exception e)
                {
                    bad.Add($"{type.Name}: {e.GetBaseException().Message}");
                }
            }
            Check(bad.Count == 0, $"all {patches.Count} Harmony patch targets resolve" + (bad.Count > 0 ? $" (not: {string.Join("; ", bad)})" : ""));
        }

        private static void CheckKeypadLayout()
        {
            var tank = LocomotiveProfiles.For("LocoS060");
            var keypad = new KeypadLayout(tank, new Settings().Aim);
            bool Matches(KeypadLayout layout, float x, float y, int row, int column, GrateZone expected)
            {
                var aim = layout.Sample(x, y, DoorAimKind.Shovel, 5f, null, default);
                var rake = layout.Sample(x, y, DoorAimKind.Rake, 5f, null, default);
                return aim.Keypad.Columns == layout.Columns && aim.Keypad.ZoneAt(row, column) == expected
                    && aim.Zone == expected && DoorAim.ZoneFor(aim.Across, aim.Depth) == expected
                    && rake.Zone == expected && rake.Kind == DoorAimKind.Rake && aim.Kind == DoorAimKind.Shovel;
            }

            Check(keypad.Columns == 2
                && Matches(keypad, 0f, 0f, 0, 0, GrateZone.BackLeft)
                && Matches(keypad, 1f, 0.333f, 0, 1, GrateZone.BackRight)
                && Matches(keypad, 0.49999997f, 1f / 3f, 1, 0, GrateZone.MidLeft)
                && Matches(keypad, 0.5f, 0.666f, 1, 1, GrateZone.MidRight)
                && Matches(keypad, 0.4f, 2f / 3f, 2, 0, GrateZone.FrontLeft)
                && Matches(keypad, 0.6f, 1f, 2, 1, GrateZone.FrontRight),
                "the S060 keypad, shovel, heap and rake agree on six cells, including the dividing lines");

            bool AllNine(LocomotiveProfile profile, ShovelAim method)
            {
                var layout = new KeypadLayout(profile, method);
                return layout.Columns == 3 && Enumerable.Range(0, GrateLayout.ZoneCount).All(i =>
                    Matches(layout, (i % 3 + 0.5f) / 3f, (i / 3 + 0.5f) / 3f, i / 3, i % 3, (GrateZone)i));
            }

            var narrow = new HashSet<string>
            {
                "LocoS060", "Jk3A", "em_fowler_4f_44422", "em_fowler_4f_4027",
                "S260N-580A", "S040N-270", "S0440NG-890", "S440NCF-400A",
            };
            Check(narrow.SetEquals(LocomotiveProfiles.CoalLiveries.Where(id =>
                new KeypadLayout(LocomotiveProfiles.For(id), ShovelAim.Keypad).Columns == 2)),
                "only the S060, JK3, both 4F liveries and four narrow-gauge engines use two keypad columns");
            Check(narrow.All(id => AllNine(LocomotiveProfiles.For(id), ShovelAim.FullKeypad)),
                "the full keypad restores the center column on every narrow firebox");
            Check(narrow.All(id => AllNine(LocomotiveProfiles.For(id), ShovelAim.Grate)),
                "grate aim keeps its full door fallback on every narrow firebox");
            Check(LocomotiveProfiles.CoalLiveries.Except(narrow).All(id => AllNine(LocomotiveProfiles.For(id), ShovelAim.Keypad))
                && AllNine(null, ShovelAim.Keypad), "the 8F, other wide layouts and unlisted cabs retain all nine keypad targets");
        }

        private static void CheckKeypadDelivery()
        {
            var car = PerLocoUpgradesChecks.MakeCar("em_fowler_4f_4027", "4F", null);
            var def = new FireboxDefinition { ID = Id, maxCoalCapacity = 60f };
            var local = new RealisticFirebox(def, car);
            var guest = new RealisticFirebox(def, car);
            var host = new RealisticFirebox(def, car);
            var sender = Net.Sender;
            var here = Net.SimulatedHereCheck;
            var method = RealisticFiring.Main.Settings.Aim;
            try
            {
                FireboxRegistry.Register(host);
                var messages = 0;
                Net.SimulatedHereCheck = _ => false;
                Net.Sender = (target, action, zone, direction, mass) =>
                {
                    messages++;
                    NetActions.Apply(target, 1, action, zone, direction, mass, null);
                };
                var profile = LocomotiveProfiles.For(car);
                bool SameBed() => local.Model.Zones.Select(z => z.Fresh).SequenceEqual(host.Model.Zones.Select(z => z.Fresh))
                    && local.Model.Zones.Select(z => z.Fresh).SequenceEqual(guest.Model.Zones.Select(z => z.Fresh));
                void Throw(ShovelAim choice, float x, float y)
                {
                    var aim = new KeypadLayout(profile, choice).Sample(x, y, DoorAimKind.Shovel, 1f, null, default);
                    local.DeliverShovelful(6f, aim.Zone, aim);
                    guest.DeliverFromClient(6f, aim);
                }

                RealisticFiring.Main.Settings.Aim = ShovelAim.FullKeypad;
                for (var row = 0; row < GrateLayout.Rows; row++)
                foreach (var x in new[] { 0.25f, 0.75f })
                    Throw(ShovelAim.Keypad, x, (row + 0.5f) / 3f);
                Check(messages == 6 && SameBed() && host.Model.Zones.All(z => Math.Abs(z.Fresh - 4f) < 1e-5f),
                    "six 4F half-row throws cover the local, guest and host beds equally even when the host uses Full keypad");

                RealisticFiring.Main.Settings.Aim = ShovelAim.Keypad;
                Throw(ShovelAim.FullKeypad, 0.1f, 0.1f);
                Check(messages == 7 && SameBed() && host.Model.Zones[(int)GrateZone.BackLeft].Fresh > 8f,
                    "a guest's full keypad keeps point placement on a host using two columns");
            }
            finally
            {
                RealisticFiring.Main.Settings.Aim = method;
                Net.Sender = sender;
                Net.SimulatedHereCheck = here;
                ((Dictionary<TrainCar, RealisticFirebox>)AccessTools.Field(typeof(FireboxRegistry), "Fireboxes").GetValue(null)).Remove(car);
            }
        }

        // The aiming keypad, off in 1.11.0, is on by default: settings saved
        // with it off get it on once, and a player's later choice stays.
        private static void CheckNewDefaults()
        {
            var fresh = new Settings();
            var saved = new Settings { ShowAimKeypad = false };
            var turnedOn = saved.ApplyNewDefaults() && saved.ShowAimKeypad;
            saved.ShowAimKeypad = false;
            var choiceKept = !saved.ApplyNewDefaults() && !saved.ShowAimKeypad;
            Check(fresh.ShowAimKeypad && turnedOn && choiceKept,
                "the aiming keypad is on by default, turned on once for settings saved with it off, and a later choice stays");
        }

        private static void CheckShedStandReload()
        {
            var sites = (Dictionary<string, List<UnityEngine.GameObject>>)AccessTools.Field(typeof(Shed.ShedStands), "ByRoundhouse").GetValue(null);
            var live = (UnityEngine.GameObject)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(UnityEngine.GameObject));
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(live, new IntPtr(1));
            try
            {
                sites.Add("adapter dead", new List<UnityEngine.GameObject> { null });
                sites.Add("adapter failed build", new List<UnityEngine.GameObject>());
                sites.Add("adapter live", new List<UnityEngine.GameObject> { live });
                Shed.ShedStands.ForgetDestroyedSites();
                Shed.ShedStands.ForgetDestroyedSites();
                Check(!sites.ContainsKey("adapter dead") && !sites.ContainsKey("adapter failed build")
                      && sites.TryGetValue("adapter live", out var kept) && kept.Count == 1 && ReferenceEquals(kept[0], live),
                    "shed reload bookkeeping retries destroyed/failed sites and keeps live stands without duplicating them");
            }
            finally
            {
                sites.Remove("adapter dead");
                sites.Remove("adapter failed build");
                sites.Remove("adapter live");
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(live, IntPtr.Zero);
            }
        }

        // The registry's first read keeps its tracks for good: one while the
        // world streams in keeps none and leaves the game's tracks and
        // turntables unwired (dvmp.22's failed loads). The shed sites' and pit
        // stops' track reads ask first whether the world has loaded.
        private static void CheckShedSitesWaitForWorld()
        {
            // By name: the checker does not reference the game's track assembly.
            var loaded = AccessTools.PropertyGetter(AccessTools.TypeByName("WorldStreamingInit"), "IsLoaded");
            var registryBase = AccessTools.TypeByName("RailTrackRegistryBase");
            // RailTracks is read as a property or a field, whichever the game has.
            var registry = new MemberInfo[]
            {
                AccessTools.PropertyGetter(AccessTools.TypeByName("RailTrackRegistry"), "RailTrackToLogicTrack"),
                (MemberInfo)AccessTools.PropertyGetter(registryBase, "RailTracks") ?? AccessTools.Field(registryBase, "RailTracks"),
                // The stands' own list of the registry's tracks.
                AccessTools.Method(typeof(Shed.ShedStands), "TracksNamed"),
            };
            var bad = new List<string>();
            foreach (var (type, name) in new[] { (typeof(Shed.ShedStands), "ExpectedSites"), (typeof(Shed.ShedStands), "ThroughPitStop"), (typeof(Shed.FoundMapSheds), "Find") })
            {
                var code = PatchProcessor.GetOriginalInstructions(AccessTools.Method(type, name));
                var asks = loaded == null ? -1 : code.FindIndex(i => i.Calls(loaded));
                var reads = code.FindIndex(i => registry.Any(r => r != null && Equals(i.operand, r)));
                if (registry.Any(r => r == null) || asks < 0 || reads < 0 || reads < asks)
                    bad.Add($"{name} (asks at {asks}, reads at {reads})");
            }
            Check(bad.Count == 0, "the shed sites and pit stops read the track registry only once the world has loaded"
                                  + (bad.Count > 0 ? $" (not: {string.Join(", ", bad)})" : ""));
        }

        private static void CheckInjectorModelPrototype()
        {
            var shippedPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "../../../../../fx/models/S282Injector.json"));
            var shipped = Newtonsoft.Json.JsonConvert.DeserializeObject<Visuals.S282InjectorData>(File.ReadAllText(shippedPath));
            shipped.Validate();
            Check(shipped.Credit == "Injector model: Lilla" && shipped.Meshes.Length == 9
                && shipped.Meshes.Sum(p => p.Triangles.Length / 3) == 5378,
                "the shipped injector contains Lilla's nine fitted parts, working linkage, and narrow stock masks");
            var model = new Visuals.S282InjectorData
            {
                Version = 3, Prototype = true, Credit = "Injector model: Lilla", SourceSha256 = new string('a', 64),
                WaterPivot = new float[3], SteamPivot = new float[3], WaterAxis = new[] { 0f, 0f, -1f },
                SteamAxis = new[] { 1f, 0f, 0f }, WaterTravel = 300f, SteamTravel = 35f,
                StemPin = new float[3], StemGuide = new[] { 0f, 0f, 1f },
                CarrierPivot = new[] { 0f, 0f, 1f }, StemAxis = new[] { 0f, 0f, 1f },
                Meshes = Enumerable.Range(0, 9).Select(i => new Visuals.S282InjectorData.Piece {
                    Name = "part " + i, Role = i == 0 ? "water" : i == 1 ? "steam" : i == 2 ? "stem" : i == 3 ? "carrier" : "body",
                    Material = "LocoS282A_Interior", Pivot = new float[3],
                    Vertices = new[] { new[] { 0f, 0f, 0f }, new[] { 1f, 0f, 0f }, new[] { 0f, 1f, 0f } },
                    Normals = Enumerable.Range(0, 3).Select(_ => new[] { 0f, 0f, 1f }).ToArray(),
                    Uv = Enumerable.Range(0, 3).Select(_ => new float[2]).ToArray(),
                    Uv2 = Enumerable.Range(0, 3).Select(_ => new float[2]).ToArray(), Triangles = new[] { 0, 1, 2 }
                }).ToArray(),
                Masks = new[] { new Visuals.S282InjectorData.Mask { Path = "Static/Cab", MeshName = "cab",
                    GeometryHash = new string('b', 64), VertexCount = 300, TriangleCounts = new[] { 100 },
                    RemovedTriangles = new[] { new[] { 1, 2 } } } }
            };
            model.Validate();
            Check(true, "the separate S282 injector prototype accepts bounded parts and narrow stock-fitting masks");
            void Reject(Action change, Action restore, string label)
            {
                var rejected = false;
                change();
                try { model.Validate(); } catch (InvalidDataException) { rejected = true; }
                finally { restore(); }
                Check(rejected, label);
            }
            Reject(() => model.Meshes[0].Triangles[0] = -1, () => model.Meshes[0].Triangles[0] = 0,
                "injector prototype rejects invalid triangle indices");
            Reject(() => model.WaterAxis[0] = float.NaN, () => model.WaterAxis[0] = 0f,
                "injector prototype rejects non-finite control axes");
            Reject(() => model.Masks[0].RemovedTriangles[0] = Enumerable.Range(0, 100).ToArray(),
                () => model.Masks[0].RemovedTriangles[0] = new[] { 1, 2 }, "injector prototype cannot remove the whole cab");
            Reject(() => model.Meshes[0].Material = "arbitrary material", () => model.Meshes[0].Material = "LocoS282A_Interior",
                "injector prototype uses only the intended stock materials");
            var wheel = (DV.CabControls.Spec.Rotary)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Rotary));
            var lever = (DV.CabControls.Spec.Lever)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Lever));
            Visuals.S282InjectorCab.Configure(wheel, model); Visuals.S282InjectorCab.Configure(lever, model);
            Check(Visuals.S282InjectorCab.WaterSourcePath == "Left/Valves/Blower/C_Blower"
                && wheel.jointAxis.x == model.WaterAxis[0] && wheel.jointAxis.y == model.WaterAxis[1]
                && wheel.jointAxis.z == model.WaterAxis[2] && !wheel.useSteppedJoint,
                "injector water control uses native blower input without percentage detents");
            var blower = (DV.CabControls.Spec.Rotary)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Rotary));
            blower.rigidbodyMass = 3f; blower.rigidbodyAngularDrag = 2f; blower.invertDirection = true;
            blower.useSteppedJoint = true; blower.notches = 37; blower.useLimits = true; blower.jointLimitMin = -120f; blower.jointLimitMax = 120f;
            blower.jointStartingPos = -90f; blower.scrollWheelHoverScroll = -2f; blower.scrollWheelUseSpringRotation = false;
            blower.jointSpring = 5f; blower.jointDamper = .3f; blower.useSpring = false;
            var nativeFields = typeof(DV.CabControls.Spec.Rotary).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.Name != "jointAxis" && f.Name != "useSteppedJoint").ToDictionary(f => f, f => f.GetValue(blower));
            Visuals.S282InjectorCab.Configure(blower, model);
            Check(nativeFields.All(p => Equals(p.Value, p.Key.GetValue(blower))),
                "continuous injector wheel retains native blower scroll, drag, limits and spring settings");
            Check(Visuals.S282InjectorCab.WaterClosedAngle(blower) == 120f,
                "water model closed pose respects the blower's inherited inverted range");
            blower.invertDirection = false;
            Check(Visuals.S282InjectorCab.WaterClosedAngle(blower) == -120f,
                "water model closed pose respects a noninverted blower range");
            blower.jointLimitMin = -180f;
            Check(Visuals.S282InjectorCab.WaterClosedAngle(blower) == -177f,
                "water model closed pose uses the same native hinge-angle clamp as the blower");
            Check(lever.notches == 3 && !lever.useSteppedJoint && !lever.steppedValueUpdate && lever.jointLimitMin == 0f
                && lever.jointLimitMax == 35f && lever.scrollWheelHoverScroll == 1f,
                "new injector steam lever allows continuous hand movement with three mouse-wheel preset targets");
            Check(NotchScroll.NextValue(0f, 3, 1) == .5f && NotchScroll.NextValue(.5f, 3, 1) == 1f
                && NotchScroll.NextValue(1f, 3, -1) == .5f && NotchScroll.NextValue(.5f, 3, -1) == 0f,
                "injector steam scroll advances Off/Prime/Feed one position at a time in either direction");
            Check(NotchScroll.NextPreset(.63f, 3, -1) == .5f && NotchScroll.NextPreset(.37f, 3, 1) == .5f
                && NotchScroll.NextPreset(.5f, 3, 1) == 1f && NotchScroll.NextPreset(.5f, 3, -1) == 0f,
                "steam-wheel presets approach the next target in the requested direction from an arbitrary hand-set position");
            Check(typeof(TrainCar).GetEvent("InteriorAboutToBeUnloaded")?.EventHandlerType == typeof(Action<UnityEngine.GameObject>),
                "injector cleanup can mark cab destruction before stock destroys its objects");
            Check(AccessTools.Field(typeof(DV.CabControls.LeverBase), "initialLocalRotation")?.FieldType == typeof(UnityEngine.Quaternion)
                && AccessTools.Field(typeof(DV.CabControls.RotaryBase), "initialLocalRotation")?.FieldType == typeof(UnityEngine.Quaternion),
                "native lever and rotary rest rotations support eased notch animation");
        }

        private static void CheckFireboxQualitySettings()
        {
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(Settings));
            using (var reader = new StringReader("<Settings />"))
            {
                var legacy = (Settings)serializer.Deserialize(reader);
                Check(legacy.FireboxQuality == FireboxQuality.High,
                    "settings saved before firebox presets retain High detail");
                Check(legacy.LowWaterAlarmVolume == 1f,
                    "old settings default the low-water alarm volume to normal");
            }
            foreach (var volume in new[] { 0f, 0.5f, 2f })
            {
                using (var writer = new StringWriter())
                {
                    serializer.Serialize(writer, new Settings { LowWaterAlarmVolume = volume });
                    using (var reader = new StringReader(writer.ToString()))
                        Check(((Settings)serializer.Deserialize(reader)).LowWaterAlarmVolume == volume,
                            $"low-water alarm volume {volume:F1} survives settings saves");
                }
            }
            var retained = true;
            foreach (FireboxQuality firebox in Enum.GetValues(typeof(FireboxQuality)))
                foreach (var chimney in EveryValue(new Settings().SmokeQuality))
                {
                    var settings = new Settings { FireboxQuality = firebox, SmokeQuality = chimney, ShowZonedCoalBed = false };
                    using (var writer = new StringWriter())
                    {
                        serializer.Serialize(writer, settings);
                        using (var reader = new StringReader(writer.ToString()))
                        {
                            var restored = (Settings)serializer.Deserialize(reader);
                            restored.ApplyNewDefaults();
                            retained &= restored.FireboxQuality == firebox && restored.SmokeQuality == chimney
                                && !restored.ShowZonedCoalBed;
                        }
                    }
                }
            using (var reader = new StringReader("<Settings><FireboxQuality>Medium</FireboxQuality></Settings>"))
            {
                var migrated = (Settings)serializer.Deserialize(reader);
                Check(migrated.FireboxQuality == FireboxQuality.Low,
                    "legacy Medium firebox preset migrates cleanly to Low");
            }
            Check(retained, "all firebox and chimney quality combinations survive settings saves independently of the visual-off switch");
        }

        private static void CheckFiremanOrders()
        {
            var oldClient = Net.ClientCheck;
            var oldSender = Net.Sender;
            // Native Unity objects are not needed here. A nonzero cached pointer
            // lets Net's null check recognize these synthetic car identities.
            Sim.FiremanRig Rig()
            {
                var car = (TrainCar)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TrainCar));
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(car, new IntPtr(1));
                var rig = (Sim.FiremanRig)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Sim.FiremanRig));
                AccessTools.Field(typeof(Sim.FiremanRig), "<Car>k__BackingField").SetValue(rig, car);
                AccessTools.Field(typeof(Sim.FiremanRig), "<CoalFireman>k__BackingField").SetValue(rig, new AutoFireman());
                return rig;
            }
            try
            {
                var a = Rig();
                var b = Rig();
                var packets = new List<(TrainCar Car, FireAction Action, float Value)>();
                Net.ClientCheck = () => true;
                Net.Sender = (car, action, zone, direction, value) => packets.Add((car, action, value));
                FiremanOrders.Order(a, FiremanMode.Road);
                FiremanOrders.Order(a, FiremanMode.Road);
                // A guest's order always goes to the host, whatever the
                // guest's view shows (audit 2026-11-09: with the host's
                // fireman on and the view at Off, Off was not sent), and
                // shows at once on the engine it was given to.
                Check(packets.Count == 2 && ReferenceEquals(packets[0].Car, a.Car)
                      && packets[0].Action == FireAction.FiremanMode && packets[0].Value == (float)FiremanMode.Road
                      && FiremanOrders.ModeOf(a) == FiremanMode.Road && FiremanOrders.ModeOf(b) == FiremanMode.Off,
                    "tablet and F7 share per-engine guest orders: each goes to the host and shows at once");
                a.Fireman.Mode = FiremanMode.Off;
                FiremanOrders.Order(a, FiremanMode.Off);
                FiremanOrders.Call(b, FiremanCall.HeavyAhead);
                Check(packets.Count == 4 && packets[2].Value == (float)FiremanMode.Off
                      && ReferenceEquals(packets[3].Car, b.Car) && packets[3].Action == FireAction.FiremanCall
                      && packets[3].Value == (float)FiremanCall.HeavyAhead && FiremanOrders.CallActive(b, FiremanCall.HeavyAhead),
                    "a guest's Off reaches the host though its view already shows Off, and its calls go to the selected engine");
                b.Fireman.Call = FiremanCall.None;
                Net.ClientCheck = () => false;
                FiremanOrders.Call(a, FiremanCall.HeavyAhead);
                var called = FiremanOrders.CallActive(a, FiremanCall.HeavyAhead) && a.Fireman.CallLeft > 0f;
                FiremanOrders.Call(a, FiremanCall.HeavyAhead);
                var cancelled = a.Fireman.Call == FiremanCall.None;
                FiremanOrders.Call(a, FiremanCall.EasingOff);
                Check(called && cancelled && FiremanOrders.CallActive(a, FiremanCall.EasingOff)
                      && packets.Count == 4 && b.Fireman.Call == FiremanCall.None,
                    "host engineer's calls activate, cancel on a second press, and stay local to their engine");
            }
            finally
            {
                Net.ClientCheck = oldClient;
                Net.Sender = oldSender;
            }
        }

        private static void CheckFiringTabletVrButtonSpec()
        {
            // The stock VR control dereferences the hand poses during Awake.
            // Exercise the production initializer without a Unity scene.
            var spec = (DV.CabControls.Spec.Button)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Button));
            Items.FiringTabletSetup.ConfigurePageButton(spec, null);
            var poses = spec.handPosesOverride;
            Check(poses != null && poses.nearTouchPose == DV.Interaction.HandPose.Generic
                  && poses.touchPose == DV.Interaction.HandPose.Generic && poses.grabPose == DV.Interaction.HandPose.Generic
                  && spec.colliderGameObjects.Length == 1 && !spec.createRigidbody && !spec.useJoints,
                "runtime tablet tabs initialize VR hand poses before control Awake and do not add a second rigidbody");
        }

        private static void CheckRetiredBrakeSetting()
        {
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(Settings));
            foreach (var oldValue in new[] { "true", "false" })
            {
                using (var reader = new StringReader("<Settings><ClickToBailOff>" + oldValue + "</ClickToBailOff>"
                    + "<FireboxQuality>Low</FireboxQuality><ShovelfulMass>4.5</ShovelfulMass><ShowOverlay>true</ShowOverlay></Settings>"))
                {
                    var restored = (Settings)serializer.Deserialize(reader);
                    using (var writer = new StringWriter())
                    {
                        serializer.Serialize(writer, restored);
                        Check(restored.FireboxQuality == FireboxQuality.Low && restored.ShovelfulMass == 4.5f && restored.ShowOverlay
                              && !writer.ToString().Contains("ClickToBailOff"),
                            $"legacy brake setting ({oldValue}) is ignored on load and omitted on save; other preferences survive");
                    }
                }
            }
        }

        // Both cores build the shared SmokeQuality, which this check sees twice:
        // an enum's values by the type of a value at hand.
        private static IEnumerable<T> EveryValue<T>(T _) where T : Enum => Enum.GetValues(typeof(T)).Cast<T>();

        private static void CheckFireIronLoading()
        {
            const float ring = Items.FireIronMesh.RingCenter - Items.FireIronMesh.RingRadius - Items.FireIronMesh.RingThickness;
            const float tip = Items.FireIronMesh.Tip + 0.002f;
            Check(Items.FireIronMount.TryFit(ring, tip, (a, b) => a >= -1.12f && b <= 0.64f, out float forward)
                  && forward >= tip - 0.64f && forward <= Items.FireIronMesh.BladeStart - 0.05f,
                "the iron slides toward the blade grip to clear a wall 64 cm from the holder");
            Check(Items.FireIronMount.TryFit(ring, tip, (a, b) => a >= -0.49f && b <= 1.27f, out float back)
                  && back <= ring + 0.49f && back >= Items.FireIronMesh.BarStart + 0.05f,
                "the iron can also slide toward the ring grip without clamping the ring");
            Check(!Items.FireIronMount.TryFit(ring, tip, (a, b) => a >= -0.80f && b <= 0.80f, out _)
                  && !Items.FireIronMount.TryFit(ring, tip, (a, b) => b <= 0.15f, out _)
                  && !Items.FireIronMount.TryFit(ring, tip, (a, b) => a >= -0.10f, out _),
                "a short gap or a grip past the straight shaft still prevents hanging the iron");
            var targets = Items.FireIronLoading.TargetMethods().ToList();
            Check(targets.Count == 2 && targets.All(m => m != null && m.DeclaringType.Assembly == typeof(StartingItemsController).Assembly),
                "fire iron patches only saved-item and purchased-item game methods");
            var resourceLoad = Items.FireIronLoading.ResourceLoad;
            foreach (var target in targets.Where(m => m != null))
            {
                var original = HarmonyLib.PatchProcessor.GetOriginalInstructions(target);
                var patched = Items.FireIronLoading.Transpiler(original, target).ToList();
                var loadIndexes = Enumerable.Range(0, original.Count).Where(i => original[i].Calls(resourceLoad)).ToList();
                var replacement = HarmonyLib.AccessTools.DeclaredMethod(typeof(Items.FireIronLoading), "LoadPrefab");
                Check(loadIndexes.Count == 1 && patched.Count == original.Count
                      && loadIndexes.All(i => patched[i].Calls(replacement)
                          && patched[i].labels.SequenceEqual(original[i].labels)
                          && patched[i].blocks.SequenceEqual(original[i].blocks))
                      && Enumerable.Range(0, original.Count).Except(loadIndexes).All(i => ReferenceEquals(patched[i], original[i])),
                    $"{target.DeclaringType.Name}.{target.Name}: redirects only the prefab lookup, preserving the stock item lifecycle");
            }
            var patches = typeof(RealisticFiring.Main).Assembly.GetTypes()
                .Where(t => t.GetCustomAttributes(typeof(HarmonyLib.HarmonyPatch), true).Length > 0);
            Check(!patches.Any(t => HarmonyLib.HarmonyMethodExtensions.GetFromType(t).Any(info => info.declaringType == typeof(UnityEngine.Resources)))
                  && !targets.Contains(resourceLoad), "no global Unity Resources.Load patch");
        }

        private static void CheckFiringTablet()
        {
            var item = typeof(DV.Customization.Gadgets.GadgetItem);
            var gadget = typeof(DV.Customization.Gadgets.GadgetBase);
            Check(AccessTools.Field(item, "gadgetPrefab")?.FieldType == gadget
                  && AccessTools.Field(item, "onlyPlaceInOneAxis")?.FieldType == typeof(bool)
                  && AccessTools.Field(gadget, "boundsCenter")?.FieldType == typeof(UnityEngine.Vector3)
                  && AccessTools.Field(gadget, "boundsSize")?.FieldType == typeof(UnityEngine.Vector3)
                  && AccessTools.Field(gadget, "requiredMountPoints")?.FieldType == typeof(int)
                  && AccessTools.Field(gadget, "removalMethod")?.FieldType == typeof(DV.Customization.Gadgets.GadgetBase.GadgetRemovalMethod)
                  && AccessTools.Field(gadget, "vrIgnoreColliders")?.FieldType == typeof(UnityEngine.Collider[])
                  && AccessTools.Field(gadget, "highlightMeshes")?.FieldType == typeof(UnityEngine.MeshFilter[])
                  && AccessTools.Field(gadget, "requirements")?.FieldType == typeof(DV.Customization.TrainCarCustomization.TrainCarCustomizerBase.TrainCarRequirements),
                "tablet's stock gadget configuration fields resolve with their expected types");
            Check(typeof(Items.FiringTabletGadget).IsSubclassOf(gadget)
                  && AccessTools.Method(item, "OnItemSaveDataRequestedInternal") != null
                  && AccessTools.Method(item, "OnItemSaveDataLoadedInternal") != null,
                "tablet uses the stock item-to-gadget serialization lifecycle");
            Check(Items.FiringTabletGadget.SavedPage(new JObject()) == 0
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = "bad" }) == 0
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = -12 }) == 0
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = 1 }) == 1
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = 2 }) == 2
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = 3 }) == 3
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = 4 }) == 4
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = 5 }) == 5
                  && Items.FiringTabletGadget.SavedPage(new JObject { ["rfTabletPage"] = long.MaxValue }) == 5
                  && FireOverlay.Pages == 3,
                "saved tablet restores all six pages without adding fireman, checklist or upgrades pages to F6; missing, invalid, and out-of-range data stays bounded");
            var framed = true;
            foreach (var fov in new[] { 30f, 31f, 45f, 65f, 90f, 110f, 120f })
                foreach (var aspect in new[] { 4d / 3d, 16d / 9d, 21d / 9d })
                {
                    var at = Items.FiringTabletHold.CameraOffset(fov, (float)aspect);
                    var halfHeight = (at.z + Items.FiringTabletScreen.ButtonFront) * Math.Tan(fov * Math.PI / 360d);
                    framed &= at.z > 0.1f
                        && at.x - Items.FiringTablet.Size.x * 0.5f > 0.03f
                        && at.y + Items.FiringTablet.Size.y * 0.5f < halfHeight
                        && at.y - Items.FiringTablet.Size.y * 0.5f > -halfHeight
                        && Math.Abs(at.x) + Items.FiringTablet.Size.x * 0.5f < halfHeight * aspect;
                }
            Check(framed, "desktop tablet keeps the placement ray clear and its whole shell in view at 30–120 degree FOV and 4:3–21:9 aspect ratios");
            var settings = new Settings { ShowOverlay = false, OverlayPage = 2 };
            FireOverlay.Step(settings);
            var first = settings.ShowOverlay && settings.OverlayPage == 0;
            FireOverlay.Step(settings);
            FireOverlay.Step(settings);
            FireOverlay.Step(settings);
            Check(first && !settings.ShowOverlay && settings.OverlayPage == 2 && !settings.GiveFiringTablet,
                "F6 retains its show/three-pages/hide cycle and does not create a tablet");
            var fresh = new Settings();
            Check(!fresh.GiveWoodCrate && !fresh.GiveRagTin && !fresh.GiveFireIron
                  && typeof(Items.FireStartingItems).GetMethod("GiveToPlayer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) != null,
                "F8's Give firewood crate and Give rag tin start unticked, beside the fire iron, and give a full container");
        }

        private static List<StartingItems.StartingItem> tabletStartingKit;
        private static InventoryItemSpec tabletStartingSpec;
        private static List<StartingItems.StartingItem> manualStartingKit;
        private static InventoryItemSpec manualStartingSpec;

        private static bool ManualStartingKitPrefix(SaveGameData data, ref List<StartingItems.StartingItem> __result)
        {
            __result = Items.FiringManualStartingItems.WithManualOnce(data, manualStartingKit, () => manualStartingSpec);
            return false;
        }

        private static bool TabletStartingKitPrefix(SaveGameData data, ref List<StartingItems.StartingItem> __result)
        {
            __result = Items.FiringTabletStartingItems.WithTabletOnce(data, tabletStartingKit, () => tabletStartingSpec);
            return false;
        }

        private static bool BothEquipmentStartingKitPrefix(SaveGameData data, ref List<StartingItems.StartingItem> __result)
        {
            __result = Items.FiringTabletStartingItems.WithTabletOnce(data, tabletStartingKit, () => tabletStartingSpec);
            __result = Items.FiringManualStartingItems.WithManualOnce(data, __result, () => manualStartingSpec);
            return false;
        }

        private static void CheckFiringManual()
        {
            var rows = Items.FiringManualContents.Entries;
            Check(rows.Length == 18 && Items.FiringManualContents.PageCount == 20
                  && Items.FiringManualContents.ContentsPage == 1,
                "the manual preserves O1's cover and fifteen lessons, with contents and the appended throttle, upgrades, and boiler water pages");
            for (var i = 0; i < rows.Length; i++)
            {
                Check(Items.FiringManualContents.TryDestination(i, 1, out var target) && target == i + 2
                      && rows[i].Area.width > 0 && rows[i].Area.yMin >= 0
                      && rows[i].Area.yMax < Items.FiringManualContents.Height,
                    $"manual contents row {i + 1} opens its printed page {i + 2}");
            }
            Check(!Items.FiringManualContents.TryDestination(-1, 1, out _)
                  && !Items.FiringManualContents.TryDestination(18, 1, out _)
                  && !Items.FiringManualContents.TryDestination(0, 0, out _)
                  && !Items.FiringManualContents.TryDestination(0, 2, out _),
                "manual links reject non-contents pages and invalid rows");
            var top = Items.FiringManualLinks.PrintedPoint(new UnityEngine.Vector2(0, 0));
            var bottom = Items.FiringManualLinks.PrintedPoint(new UnityEngine.Vector2(1184, 1684));
            Check(top.x > 0 && top.z < 0 && bottom.x < 0 && bottom.z > 0,
                "manual print maps left to +x and top to -z, the portrait orientation confirmed in the brake booklet");
            var touch = (DV.CabControls.Spec.Touchscreen)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Touchscreen));
            touch.handPosesOverride = new DV.Interaction.InteractionHandPoses();
            var originalPoses = touch.handPosesOverride;
            touch.createRigidbody = true;
            touch.maxVRTolerance = 1f;
            touch.hoverVerticalOffset = 0f;
            Items.FiringManualControl.ConfigureGrid(touch, rows.Length);
            Check(touch.handPosesOverride != null && touch.gridSize.x == 1 && touch.gridSize.y == rows.Length
                  && touch.createRigidbody && ReferenceEquals(touch.handPosesOverride, originalPoses)
                  && touch.maxVRTolerance == 1f && touch.hoverVerticalOffset == 0f
                  && !touch.flipHorizontalCoords && !touch.flipVerticalCoords && touch.useEntireScreen,
                "manual grid override preserves the stock touchscreen poses, rigidbody, VR tolerance, and hover height");
            Check(typeof(PageBook).GetMethod("FlipTo", new[] { typeof(int) }) != null
                  && typeof(PageBook).GetMethod("OnItemSaveDataRequested")?.ReturnType == typeof(JObject)
                  && typeof(PageBook).GetEvent("PageFlipped") != null
                  && Items.FiringManual.SourcePrefab == "VehicleCatalog",
                "manual retains the stock portrait catalog's grips, page-flip API, and page-save contract");
            var book = (PageBook)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PageBook));
            book.currentPage = 13;
            var saved = book.OnItemSaveDataRequested(new JObject());
            Check((int)saved["BookletPageNumber"] == 13, "manual page 13 saves with the stock BookletPageNumber key");
            book.currentPage = 0;
            Check(book.OnItemSaveDataRequested(saved)["BookletPageNumber"] == null, "returning to the cover clears the saved page as stock booklets do");
            InventoryItemSpec Spec(string name)
            {
                var value = (InventoryItemSpec)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(InventoryItemSpec));
                AccessTools.Field(typeof(InventoryItemSpec), "itemPrefabName").SetValue(value, name);
                return value;
            }
            var manual = Spec(Items.FiringManual.PrefabName);
            var basic = new List<StartingItems.StartingItem>();
            var steam = new List<StartingItems.StartingItem> { new StartingItems.StartingItem { item = Spec("shovel") } };
            var kit = Items.FiringManualStartingItems.WithManual(steam, () => manual);
            Check(ReferenceEquals(basic, Items.FiringManualStartingItems.WithManual(basic, () => throw new Exception("unused")))
                  && kit.Count == 2 && steam.Count == 1 && kit[1].ItemPrefabName == Items.FiringManual.PrefabName
                  && ReferenceEquals(kit, Items.FiringManualStartingItems.WithManual(kit, () => throw new Exception("duplicate")))
                  && ReferenceEquals(steam, Items.FiringManualStartingItems.WithManual(steam, () => null)),
                "steam starting kits gain one manual without mutating assets or duplicating an existing entry; missing templates are safe");
            var catalog = new List<StartingItems.StartingItem>
            {
                new StartingItems.StartingItem { item = Spec(Items.FiringManual.SourcePrefab) },
            };
            var manuals = Items.FiringManualStartingItems.WithManual(catalog, () => manual);
            Check(manuals.Count == 2 && catalog.Count == 1 && manuals[1].ItemPrefabName == Items.FiringManual.PrefabName
                  && manuals[1].backpackPriority && manuals[1].allowDuplicates
                  && ReferenceEquals(manuals, Items.FiringManualStartingItems.WithManual(manuals, () => throw new Exception("duplicate"))),
                "a catalog starting kit without a steam shovel also gains the firing manual once");
            var givenKey = Items.FiringManualStartingItems.GivenKey;
            var data = new SaveGameData();
            var offered = Items.FiringManualStartingItems.WithManualOnce(data, catalog, () => manual);
            data.SetInt("unrelated", 42);
            var reloaded = SaveGameData.LoadFromString(data.GetJsonString());
            Check(offered.Count == 2 && catalog.Count == 1 && reloaded.GetBool(givenKey) == true
                  && reloaded.GetInt("unrelated") == 42
                  && ReferenceEquals(catalog, Items.FiringManualStartingItems.WithManualOnce(reloaded, catalog, () => throw new Exception("already given"))),
                "the manual's per-save gift flag survives stock JSON save/reload and prevents rebuilding a discarded manual");
            var fresh = new SaveGameData();
            Check(Items.FiringManualStartingItems.WithManualOnce(fresh, steam, () => manual).Count == 2
                  && fresh.GetBool(givenKey) == true,
                "another save independently receives its first manual with the steam kit");
            var retry = new SaveGameData();
            Check(ReferenceEquals(catalog, Items.FiringManualStartingItems.WithManualOnce(null, catalog, () => throw new Exception("no save")))
                  && Items.FiringManualStartingItems.WithManualOnce(retry, null, () => throw new Exception("no kit")) == null
                  && ReferenceEquals(basic, Items.FiringManualStartingItems.WithManualOnce(retry, basic, () => throw new Exception("ineligible")))
                  && ReferenceEquals(catalog, Items.FiringManualStartingItems.WithManualOnce(retry, catalog, () => null))
                  && retry.GetBool(givenKey) != true,
                "absent save data, ineligible kits and unavailable manual templates do not consume the gift");
            var creationFailed = false;
            try { Items.FiringManualStartingItems.WithManualOnce(retry, catalog, () => throw new InvalidOperationException("template unavailable")); }
            catch (InvalidOperationException) { creationFailed = true; }
            Check(creationFailed && retry.GetBool(givenKey) != true
                  && Items.FiringManualStartingItems.WithManualOnce(retry, catalog, () => manual).Count == 2
                  && retry.GetBool(givenKey) == true,
                "a failed template can be retried on a later load without losing the one-time grant");
            var included = new SaveGameData();
            Check(ReferenceEquals(manuals, Items.FiringManualStartingItems.WithManualOnce(included, manuals, () => throw new Exception("already included")))
                  && included.GetBool(givenKey) == true,
                "an existing manual kit entry marks the gift without adding or building another");
            var startingMethod = AccessTools.DeclaredMethod(typeof(StartingItemsController), "GetStartingItemsPrefabs");
            var safeguard = AccessTools.DeclaredMethod(typeof(StartingItemsController), "StartingItemsSafeguard");
            var harmony = new Harmony("RealisticFiring.AdapterCheck.ManualStartingKit");
            try
            {
                manualStartingKit = catalog;
                manualStartingSpec = manual;
                harmony.Patch(startingMethod, prefix: new HarmonyMethod(typeof(Program), nameof(ManualStartingKitPrefix)));
                harmony.CreateClassProcessor(typeof(Items.FiringManualStartingItems)).Patch();
                var controller = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(StartingItemsController));
                StorageItemData Saved(string name, int slot = -1) => new StorageItemData(name,
                    UnityEngine.Vector3.zero, UnityEngine.Quaternion.identity, true, inventorySlotIndex: slot);
                var inventory = new List<StorageItemData>();
                var combined = new List<StorageItemData> { Saved(Items.FiringManual.SourcePrefab, 0), Saved("other", 12) };
                var save = new SaveGameData();
                safeguard.Invoke(controller, new object[] { inventory, combined, save, true });
                Check(inventory.Count == 1 && inventory[0].itemPrefabName == Items.FiringManual.PrefabName
                      && inventory[0].inventorySlotIndex == 13 && inventory[0].belongsToPlayer
                      && save.GetBool(givenKey) == true,
                    "the stock manual safeguard puts a missing firing manual in a free backpack slot beside an existing catalog");
                inventory.Clear();
                save = SaveGameData.LoadFromString(save.GetJsonString());
                safeguard.Invoke(controller, new object[] { inventory, combined, save, false });
                Check(inventory.Count == 0 && combined.Count == 2,
                    "the stock safeguard respects disposal after the gift, even when no firing manual remains in the save");
                combined.Add(Saved(Items.FiringManual.PrefabName));
                var existing = new SaveGameData();
                safeguard.Invoke(controller, new object[] { inventory, combined, existing, false });
                Check(inventory.Count == 0 && combined.Count == 3 && existing.GetBool(givenKey) == true,
                    "a manual saved in world, lost-and-found or other storage satisfies the first gift without a replacement");
                combined.Add(Saved(Items.FiringManual.PrefabName, 14));
                safeguard.Invoke(controller, new object[] { inventory, combined, existing, false });
                Check(inventory.Count == 0 && combined.Count == 4,
                    "the manual safeguard preserves additional copies without granting another");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                manualStartingKit = null;
                manualStartingSpec = null;
            }
        }

        private static void CheckFiringTabletStartingItems()
        {
            var prefabName = AccessTools.Field(typeof(InventoryItemSpec), "itemPrefabName");
            InventoryItemSpec Spec(string name)
            {
                // Only the serialized prefab name is needed; no Unity object is created.
                var spec = (InventoryItemSpec)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(InventoryItemSpec));
                prefabName.SetValue(spec, name);
                return spec;
            }
            var radio = new StartingItems.StartingItem { item = Spec("Radio"), preferredRelativeSlot = 0 };
            var shovel = new StartingItems.StartingItem { item = Spec("shovel"), preferredRelativeSlot = 3 };
            var tablet = Spec(Items.FiringTablet.PrefabName);
            var basic = new List<StartingItems.StartingItem> { radio };
            var steam = new List<StartingItems.StartingItem> { radio, shovel };
            var built = 0;
            InventoryItemSpec Tablet() { built++; return tablet; }
            Check(ReferenceEquals(basic, Items.FiringTabletStartingItems.WithTablet(basic, Tablet)) && built == 0,
                "a starting kit without the shovel stays unchanged and never builds a tablet");
            tabletStartingKit = Items.FiringTabletStartingItems.WithTablet(steam, Tablet);
            Check(built == 1 && tabletStartingKit.Count == 3 && steam.Count == 2
                  && tabletStartingKit.Select(i => i.ItemPrefabName).Take(2).SequenceEqual(steam.Select(i => i.ItemPrefabName))
                  && tabletStartingKit.Last().ItemPrefabName == Items.FiringTablet.PrefabName
                  && tabletStartingKit.Last().allowDuplicates,
                "the steam kit gets one purchasable tablet in a copy, preserving the shared asset and existing item order");
            Check(ReferenceEquals(tabletStartingKit, Items.FiringTabletStartingItems.WithTablet(tabletStartingKit, Tablet)) && built == 1,
                "a starting kit already containing the tablet does not add or build another");
            Check(ReferenceEquals(steam, Items.FiringTabletStartingItems.WithTablet(steam, () => null))
                  && Items.FiringTabletStartingItems.WithTablet(null, Tablet) == null,
                "a missing tablet template or missing kit leaves the stock loader's result intact");

            var givenKey = Items.FiringTabletStartingItems.GivenKey;
            var data = new SaveGameData();
            Check(Items.FiringTabletStartingItems.WithTabletOnce(data, steam, () => tablet).Count == 3
                  && data.GetBool(givenKey) == true,
                "the first steam kit marks the tablet gift in that save");
            var reloaded = SaveGameData.LoadFromString(data.GetJsonString());
            Check(ReferenceEquals(steam, Items.FiringTabletStartingItems.WithTabletOnce(reloaded, steam, () => throw new Exception("already given")))
                  && reloaded.GetBool(givenKey) == true,
                "the tablet gift survives stock JSON save/reload and does not rebuild a discarded tablet");
            var retry = new SaveGameData();
            Check(ReferenceEquals(steam, Items.FiringTabletStartingItems.WithTabletOnce(null, steam, () => throw new Exception("no save")))
                  && Items.FiringTabletStartingItems.WithTabletOnce(retry, null, () => throw new Exception("no kit")) == null
                  && ReferenceEquals(basic, Items.FiringTabletStartingItems.WithTabletOnce(retry, basic, () => throw new Exception("ineligible")))
                  && ReferenceEquals(steam, Items.FiringTabletStartingItems.WithTabletOnce(retry, steam, () => null))
                  && retry.GetBool(givenKey) != true,
                "an ineligible kit, missing save or unavailable tablet template does not consume the tablet gift");
            var creationFailed = false;
            try { Items.FiringTabletStartingItems.WithTabletOnce(retry, steam, () => throw new InvalidOperationException("template unavailable")); }
            catch (InvalidOperationException) { creationFailed = true; }
            Check(creationFailed && retry.GetBool(givenKey) != true
                  && Items.FiringTabletStartingItems.WithTabletOnce(retry, steam, () => tablet).Count == 3
                  && retry.GetBool(givenKey) == true,
                "a failed tablet template can be retried independently of other saves");
            var included = new SaveGameData();
            Check(ReferenceEquals(tabletStartingKit, Items.FiringTabletStartingItems.WithTabletOnce(included, tabletStartingKit, () => throw new Exception("already included")))
                  && included.GetBool(givenKey) == true,
                "an existing tablet kit entry consumes the gift without a duplicate");
            var manual = Spec(Items.FiringManual.PrefabName);
            var bothSave = new SaveGameData();
            var both = Items.FiringManualStartingItems.WithManualOnce(bothSave, steam, () => manual);
            both = Items.FiringTabletStartingItems.WithTabletOnce(bothSave, both, () => tablet);
            var reverseSave = new SaveGameData();
            var reverse = Items.FiringTabletStartingItems.WithTabletOnce(reverseSave, steam, () => tablet);
            reverse = Items.FiringManualStartingItems.WithManualOnce(reverseSave, reverse, () => manual);
            Check(both.Count == 4 && reverse.Count == 4 && steam.Count == 2
                  && bothSave.GetBool(givenKey) == true && reverseSave.GetBool(givenKey) == true
                  && bothSave.GetBool(Items.FiringManualStartingItems.GivenKey) == true
                  && reverseSave.GetBool(Items.FiringManualStartingItems.GivenKey) == true,
                "manual and tablet gifts coexist in either postfix order with independent save keys");
            var manualGiven = new SaveGameData();
            manualGiven.SetBool(Items.FiringManualStartingItems.GivenKey, true);
            Check(Items.FiringTabletStartingItems.WithTabletOnce(manualGiven, steam, () => tablet).Count == 3
                  && manualGiven.GetBool(givenKey) == true,
                "a save that already received its manual can still receive its first tablet");

            var target = AccessTools.DeclaredMethod(typeof(StartingItemsController), "GetStartingItemsPrefabs");
            var safeguard = AccessTools.DeclaredMethod(typeof(StartingItemsController), "StartingItemsSafeguard");
            Check(target?.ReturnType == typeof(List<StartingItems.StartingItem>) && safeguard != null,
                "tablet starting equipment hooks the resolved kit used by the stock save safeguard");
            if (target == null || safeguard == null)
                return;
            var harmony = new Harmony("RealisticFiring.AdapterCheck.TabletStartingKit");
            try
            {
                // Feed the save-aware kit to the real stock safeguard, without loading Unity resources.
                tabletStartingKit = steam;
                tabletStartingSpec = tablet;
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(Program), nameof(TabletStartingKitPrefix)));
                harmony.CreateClassProcessor(typeof(Items.FiringTabletStartingItems)).Patch();
                var controller = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(StartingItemsController));
                StorageItemData Saved(string name, int slot = -1) => new StorageItemData(name,
                    UnityEngine.Vector3.zero, UnityEngine.Quaternion.identity, true, inventorySlotIndex: slot);
                var inventory = new List<StorageItemData>();
                var combined = new List<StorageItemData> { Saved("Radio", 0), Saved("shovel", 3), Saved("other", 12) };
                var save = new SaveGameData();
                safeguard.Invoke(controller, new object[] { inventory, combined, save, true });
                Check(inventory.Count == 1 && inventory[0].itemPrefabName == Items.FiringTablet.PrefabName
                      && inventory[0].inventorySlotIndex == 13 && inventory[0].belongsToPlayer && save.GetBool(givenKey) == true,
                    "the stock safeguard grants the tablet in the next free backpack slot without displacing existing gear");
                var fullBackpack = Enumerable.Range(0, 36).Where(slot => slot < 4 || slot == 11 || slot >= 12)
                    .Select(slot => Saved("gear-" + slot, slot)).ToList();
                fullBackpack.Single(i => i.inventorySlotIndex == 0).itemPrefabName = "Radio";
                fullBackpack.Single(i => i.inventorySlotIndex == 35).itemPrefabName = "shovel";
                var overflow = new List<StorageItemData>();
                safeguard.Invoke(controller, new object[] { overflow, fullBackpack, new SaveGameData(), true });
                Check(overflow.Count == 1 && overflow[0].itemPrefabName == Items.FiringTablet.PrefabName
                      && overflow[0].inventorySlotIndex == 4 && fullBackpack.Count == 29,
                    "an Engineer-style full backpack puts the tablet in a free hotbar slot without replacing any starting gear");
                inventory.Clear();
                save = SaveGameData.LoadFromString(save.GetJsonString());
                safeguard.Invoke(controller, new object[] { inventory, combined, save, false });
                Check(inventory.Count == 0 && combined.Count == 3,
                    "the stock safeguard respects tablet disposal after the gift and stock save/reload");
                combined.Add(Saved(Items.FiringTablet.PrefabName));
                var existing = new SaveGameData();
                safeguard.Invoke(controller, new object[] { inventory, combined, existing, false });
                Check(inventory.Count == 0 && combined.Count == 4 && existing.GetBool(givenKey) == true,
                    "a saved tablet in world, lost-and-found or mounted storage satisfies and marks the first gift");
                combined.Add(Saved(Items.FiringTablet.PrefabName, 14));
                safeguard.Invoke(controller, new object[] { inventory, combined, existing, false });
                Check(inventory.Count == 0 && combined.Count == 5,
                    "the stock starting-kit safeguard preserves additional purchased tablets");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                tabletStartingKit = null;
                tabletStartingSpec = null;
            }
            foreach (var reversed in new[] { false, true })
            {
                var bothPatches = new Harmony("RealisticFiring.AdapterCheck.BothEquipment." + reversed);
                try
                {
                    tabletStartingKit = steam; tabletStartingSpec = tablet; manualStartingSpec = manual;
                    // The prefix supplies synthetic metadata without Unity resources.
                    // The real postfixes must still bind the stock data parameter
                    // and run safely after that prefix skips the original method.
                    bothPatches.Patch(target, prefix: new HarmonyMethod(typeof(Program), nameof(BothEquipmentStartingKitPrefix)));
                    var patches = new[] { typeof(Items.FiringManualStartingItems), typeof(Items.FiringTabletStartingItems) };
                    foreach (var patch in reversed ? patches.Reverse() : patches)
                        bothPatches.CreateClassProcessor(patch).Patch();
                    var controller = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(StartingItemsController));
                    var save = new SaveGameData();
                    var offered = (List<StartingItems.StartingItem>)target.Invoke(controller, new object[] { save });
                    var reloadedSave = SaveGameData.LoadFromString(save.GetJsonString());
                    var later = (List<StartingItems.StartingItem>)target.Invoke(controller, new object[] { reloadedSave });
                    Check(offered.Count == 4 && later.Count == steam.Count
                          && save.GetBool(givenKey) == true && save.GetBool(Items.FiringManualStartingItems.GivenKey) == true,
                        "both real starting-item postfixes bind and run after a skipping prefix, in patch order " + reversed);
                }
                finally
                {
                    bothPatches.UnpatchAll(bothPatches.Id);
                    tabletStartingKit = null; tabletStartingSpec = manualStartingSpec = null;
                }
            }
        }

        // Skin Manager rewrites the game's saved-item and purchased-item
        // methods to make items through its own loaders: with its patches in
        // first, as Info.json's LoadAfter has it, the fire iron's lookup must
        // be redirected in those loaders, and the game methods keep Skin
        // Manager's calls.
        private static void CheckSkinManagerFireIron(string path)
        {
            const string skinId = "SkinManagerMod";
            const string mineId = "RealisticFiring.AdapterCheck.SkinManager";
            var resolve = ModResolver(path);
            AppDomain.CurrentDomain.AssemblyResolve += resolve;
            try
            {
                var assembly = Assembly.LoadFrom(path);
                var loaders = Items.SkinManagerFireIronLoading.Targets();
                var resourceLoad = Items.FireIronLoading.ResourceLoad;
                var replacement = HarmonyLib.AccessTools.DeclaredMethod(typeof(Items.FireIronLoading), "LoadPrefab");
                Check(loaders.Count == 2 && Items.SkinManagerFireIronLoading.Found && Items.SkinManagerFireIronLoading.Prepare(),
                    $"Skin Manager (assembly {assembly.GetName().Version}): both item loaders found");
                foreach (var loader in loaders)
                {
                    var original = HarmonyLib.PatchProcessor.GetOriginalInstructions(loader);
                    var patched = Items.SkinManagerFireIronLoading.Transpiler(original, loader).ToList();
                    var loads = Enumerable.Range(0, original.Count).Where(i => original[i].Calls(resourceLoad)).ToList();
                    Check(loads.Count == 1 && patched.Count == original.Count && loads.All(i => patched[i].Calls(replacement))
                          && Enumerable.Range(0, original.Count).Except(loads).All(i => ReferenceEquals(patched[i], original[i])),
                        $"Skin Manager's {loader.DeclaringType.Name}.{loader.Name}: redirects only its prefab lookup");
                }

                var skin = new HarmonyLib.Harmony(skinId);
                foreach (var name in new[] { "SkinManagerMod.Patches.ShopPatches", "SkinManagerMod.Patches.InventoryPatches" })
                    skin.CreateClassProcessor(assembly.GetType(name, true)).Patch();
                var mine = new HarmonyLib.Harmony(mineId);
                mine.CreateClassProcessor(typeof(Items.FireIronLoading)).Patch();
                mine.CreateClassProcessor(typeof(Items.SkinManagerFireIronLoading)).Patch();
                mine.CreateClassProcessor(typeof(Items.PurchaseGuard)).Patch();
                var games = Items.FireIronLoading.TargetMethods().ToList();
                var gamesKeepSkin = games.All(game =>
                {
                    var current = HarmonyLib.PatchProcessor.GetCurrentInstructions(game);
                    return !current.Any(i => i.Calls(resourceLoad))
                           && current.Any(i => i.operand is MethodInfo m && loaders.Contains(m));
                });
                var loadersRedirected = loaders.All(loader =>
                {
                    var current = HarmonyLib.PatchProcessor.GetCurrentInstructions(loader);
                    return current.Count(i => i.Calls(replacement)) == 1 && !current.Any(i => i.Calls(resourceLoad));
                });
                Check(gamesKeepSkin && loadersRedirected,
                    "with Skin Manager patched first, the game methods make items through its loaders and the fire iron is found there");
            }
            catch (Exception e)
            {
                Check(false, "Skin Manager fire iron lookup: " + e.GetBaseException().Message);
            }
            finally
            {
                new HarmonyLib.Harmony(mineId).UnpatchAll(mineId);
                new HarmonyLib.Harmony(skinId).UnpatchAll(skinId);
                AppDomain.CurrentDomain.AssemblyResolve -= resolve;
            }
        }

        // Resolves an installed mod's dependencies from its folder, the
        // game's Managed folder and Unity Mod Manager's, and the other mods'
        // folders, without adding the game's mscorlib to MONO_PATH and
        // replacing Mono's own core library.
        // DV Seasons: the state the chimney's steam and the mod's ambient read
        // by reflection is where SeasonsMod looks for it, and the stock
        // boiler's cooling it retargets still has its one 25 °C, so a cold
        // boiler matches what the stock boiler cools toward.
        private static void CheckDvSeasons(string path)
        {
            var resolve = ModResolver(path);
            AppDomain.CurrentDomain.AssemblyResolve += resolve;
            try
            {
                var assembly = Assembly.LoadFrom(path);
                var (runtime, currentState) = SeasonsMod.Resolve(assembly.GetType(SeasonsMod.MainType));
                var state = currentState?.PropertyType;
                Check(runtime != null && currentState != null && state?.FullName == SeasonsMod.StateType
                      && state.GetProperty(SeasonsMod.TemperatureProperty)?.PropertyType == typeof(float)
                      && new[] { "Current", "Next", "Transition", "SnowAmount" }.All(p => state.GetProperty(p) != null),
                    $"DV Seasons (assembly {assembly.GetName().Version}): its runtime's current state and temperature are where the mod reads them");
                // Check the installed mod's discovery rules without running Unity.
                bool UsesLiteral(Type type, string method, string value) =>
                    type != null && AccessTools.Method(type, method) is MethodInfo target &&
                    PatchProcessor.GetOriginalInstructions(target).Any(i => i.opcode == System.Reflection.Emit.OpCodes.Ldstr
                        && i.operand is string literal && literal.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0);
                var registry = assembly.GetType("DVSeasons.Mod.SnowVehicleRegistry");
                var tender = assembly.GetType("DVSeasons.Mod.TenderCoalSnowController");
                if (registry != null)
                    Check(UsesLiteral(registry, "PartInterior", "interior")
                          && UsesLiteral(typeof(Visuals.ZonedCoalBed), "BuildMesh", "interior")
                          && UsesLiteral(typeof(Visuals.ZonedCoalBed), "BuildTiles", "interior"),
                        "DV Seasons recognizes the continuous and tiled firebox roots as interior");
                if (tender != null)
                    Check(UsesLiteral(tender, "Register", "Coal_01d")
                          && UsesLiteral(typeof(Visuals.ZonedCoalBed), "PinFireboxCoal", "Coal_01d"),
                        "the firebox pins the dry texture targeted by the tender snow scan");
                var cooling = HarmonyLib.AccessTools.Method(typeof(Boiler), "SimulateSteamConsumption");
                var ambient = cooling != null
                    ? HarmonyLib.PatchProcessor.GetOriginalInstructions(cooling)
                        .Count(i => i.opcode == System.Reflection.Emit.OpCodes.Ldc_R4 && i.operand is float f && Math.Abs(f - SimConsts.OUTSIDE_TEMPERATURE) < 1e-4f)
                    : 0;
                Check(ambient == 1, "the stock boiler cools toward one outside temperature, which DV Seasons retargets and the mod's cold boiler follows");
            }
            catch (Exception e)
            {
                Check(false, $"DV Seasons could not be checked: {e.GetType().Name}: {e.Message}");
            }
            finally
            {
                AppDomain.CurrentDomain.AssemblyResolve -= resolve;
            }
        }

        private static ResolveEventHandler ModResolver(string path)
        {
            var modFolder = Path.GetDirectoryName(path);
            var game = Environment.GetEnvironmentVariable("DV_INSTALL_DIR")
                       ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/Steam/steamapps/common/Derail Valley");
            var managed = Path.Combine(game, "DerailValley_Data", "Managed");
            var mods = Path.Combine(game, "Mods");
            var folders = new[] { modFolder, managed, Path.Combine(managed, "UnityModManager") }
                .Concat(Directory.Exists(mods) ? Directory.GetDirectories(mods) : new string[0]).ToArray();
            return (_, request) =>
            {
                var name = new AssemblyName(request.Name).Name;
                if (name == "mscorlib" || name == "netstandard" || name.StartsWith("System", StringComparison.Ordinal))
                    return null;
                var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name);
                if (loaded != null)
                    return loaded;
                foreach (var folder in folders)
                {
                    var file = Path.Combine(folder, name + ".dll");
                    if (File.Exists(file))
                        return Assembly.LoadFrom(file);
                }
                return null;
            };
        }

        // The load-hang guard patches the game's pool coroutine and TrainCar.Awake
        // with finalizers: Harmony must accept both against the installed game.
        // A purchase that fails must free the registers: the guard's finalizer
        // installs beside the fire iron's transpiler on the shops' coroutine,
        // and the fields it recovers with are there.
        private static void CheckPurchaseGuard()
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.Purchase");
            try
            {
                harmony.CreateClassProcessor(typeof(Items.FireIronLoading)).Patch();
                harmony.CreateClassProcessor(typeof(Items.PurchaseGuard)).Patch();
                // Skin Manager is not loaded yet here: its class skips itself.
                var skinPatched = harmony.CreateClassProcessor(typeof(Items.SkinManagerFireIronLoading)).Patch();
                Check(!Items.SkinManagerFireIronLoading.Prepare() && (skinPatched == null || skinPatched.Count == 0)
                      && !Items.SkinManagerFireIronLoading.Found,
                    "without Skin Manager its fire iron lookup patches nothing and does not fail");
                var info = HarmonyLib.Harmony.GetPatchInfo(Items.PurchaseGuard.TargetMethod());
                Check(info?.Finalizers.Count == 1 && info.Transpilers.Count == 1 && Items.PurchaseGuard.Resolves,
                    "a failed purchase frees the registers: the guard installs beside the iron's lookup and finds the shops' queue");
            }
            catch (Exception e)
            {
                Check(false, $"the purchase guard installs ({e.GetType().Name}: {e.Message})");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        private static void CheckCarPoolGuard()
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.CarPool");
            try
            {
                harmony.CreateClassProcessor(typeof(RealisticFiring.Patches.CarPoolGuard)).Patch();
                harmony.CreateClassProcessor(typeof(RealisticFiring.Patches.TrainCarAwakeReport)).Patch();
                var pool = HarmonyLib.AccessTools.EnumeratorMoveNext(HarmonyLib.AccessTools.Method(typeof(CarSpawner), "InitPoolCoro"));
                var awake = HarmonyLib.AccessTools.Method(typeof(TrainCar), "Awake");
                Check(HarmonyLib.Harmony.GetPatchInfo(pool)?.Finalizers.Count == 1 && HarmonyLib.Harmony.GetPatchInfo(awake)?.Finalizers.Count == 1,
                    "the load-hang guard's finalizers install on the car pool's coroutine and TrainCar.Awake");
            }
            catch (Exception e)
            {
                Check(false, $"the load-hang guard's finalizers install ({e.GetType().Name}: {e.Message})");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        // The game's HUD keeps a gauge handler from a cab it no longer shows
        // (#365): with its controls cleared, the handler is skipped, not thrown.
        private static void CheckHudStaleGaugeGuard()
        {
            var harmony = new HarmonyLib.Harmony("RealisticFiring.AdapterCheck.HudGauges");
            try
            {
                harmony.CreateClassProcessor(typeof(RealisticFiring.Patches.HudStaleGaugeGuard)).Patch();
                var meters = harmony.CreateClassProcessor(typeof(RealisticFiring.Patches.HudUnits)).Patch();
                Check(meters.Count == 11, "third-person units patch all eleven stock readouts");
                var fire = HarmonyLib.AccessTools.Method(typeof(DV.HUD.LocoHUDProvider), "FireTemperatureUpdated");
                var brake = HarmonyLib.AccessTools.Method(typeof(DV.HUD.LocoHUDProvider), "MainResMeterUpdated");
                var handbrake = HarmonyLib.AccessTools.Method(typeof(DV.HUD.LocoHUDProvider), "HandbrakeVisualUpdated");
                var patched = HarmonyLib.Harmony.GetAllPatchedMethods().Count(m => m.DeclaringType == typeof(DV.HUD.LocoHUDProvider));
                Check(patched >= 100 && new[] { fire, brake, handbrake }.All(m => HarmonyLib.Harmony.GetPatchInfo(m)?.Prefixes.Count == 1),
                    $"the stale HUD gauge guard covers the HUD's gauge and control handlers ({patched} patched)");
                var hud = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.HUD.LocoHUDProvider));
                var quiet = true;
                foreach (var m in new[] { fire, brake, handbrake })
                {
                    try { m.Invoke(hud, new object[] { 1f }); }
                    catch (Exception) { quiet = false; }
                }
                Check(quiet, "a gauge update reaching the HUD with no controls is skipped, not thrown (#365)");
            }
            catch (Exception e)
            {
                Check(false, $"the stale HUD gauge guard installs ({e.GetType().Name}: {e.Message})");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        // An unnotched lever held by a VR hand keeps its spring's target with
        // it (SpringFollowsHand): told from the mouse's by the game's own types.
        private static void CheckVrLeverHold()
        {
            var controls = typeof(DV.CabControls.ControlImplBase).Assembly;
            var vr = controls.GetType("DV.CabControls.VRTK.LeverVRTK");
            var mouse = controls.GetType("DV.CabControls.NonVR.LeverNonVR");
            Check(vr != null && mouse != null, "the game's VR and mouse lever types are found by name");
            Check(vr != null && RealisticFiring.Visuals.SpringFollowsHand.IsVrControl(vr), "a VR lever's spring target follows the hand");
            Check(mouse != null && !RealisticFiring.Visuals.SpringFollowsHand.IsVrControl(mouse), "a mouse lever is left to the game's own grab");
            Check(RealisticFiring.Visuals.SpringFollowsHand.Held(62f, true, 0f, 50f) == 50f
                  && RealisticFiring.Visuals.SpringFollowsHand.Held(-3f, true, 0f, 50f) == 0f
                  && RealisticFiring.Visuals.SpringFollowsHand.Held(31f, true, 0f, 50f) == 31f,
                "the held target stays within the lever's limits and is otherwise where the hand left it");
            Check(typeof(RealisticFiring.Visuals.SpringFollowsHand).GetMethod("LateUpdate",
                      System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) != null,
                "the hold runs after the game's own update");

            // The S282's water wheel is held the same way, and its cloned
            // steam lever loses the sand lever's hand guide (AdensWorld,
            // Nexus, 2026-11-12).
            var wheelVr = controls.GetType("DV.CabControls.VRTK.RotaryVRTK");
            var wheelMouse = controls.GetType("DV.CabControls.NonVR.RotaryNonVR");
            Check(wheelVr != null && RealisticFiring.Visuals.SpringFollowsHand.IsVrControl(wheelVr)
                  && wheelMouse != null && !RealisticFiring.Visuals.SpringFollowsHand.IsVrControl(wheelMouse),
                "a VR wheel is told from the mouse's, as a lever is");
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var cab = typeof(RealisticFiring.Visuals.S282InjectorCab);
            var holds = PatchProcessor.GetOriginalInstructions(cab.GetMethod("TryAttach", hidden))
                .Count(i => i.operand is System.Reflection.MethodInfo m && m.Name == "AddComponent" && m.IsGenericMethod
                            && m.GetGenericArguments()[0] == typeof(RealisticFiring.Visuals.SpringFollowsHand));
            Check(holds == 2, $"the S282 injector's water wheel and steam lever both follow a VR hand ({holds} holds)");
            var strips = PatchProcessor.GetOriginalInstructions(cab.GetMethod("Control", hidden))
                .Any(i => i.operand is System.Reflection.MethodInfo m && m.Name == "StripHandGuides");
            var guides = PatchProcessor.GetOriginalInstructions(cab.GetMethod("StripHandGuides", hidden))
                .Any(i => i.operand is System.Reflection.MethodInfo m && m.Name == "GetComponents" && m.IsGenericMethod
                          && m.GetGenericArguments()[0].Name == "AHandPoseSnapper");
            Check(strips && guides, "a cloned injector lever drops its source's VR hand guides");

            // The three-notch injector steam valves are left unnotched for a
            // VR hand (tracker #48: the stepped joint's spring held the hand
            // at Off, then flung the handle to Feed), on every engine that
            // has them, and kept notched for the mouse.
            var hand = typeof(RealisticFiring.Visuals.SpringFollowsHand);
            Check(PatchProcessor.GetOriginalInstructions(hand.GetProperty("HandsTurnByForce", hidden).GetGetMethod(true))
                      .Any(i => i.operand is System.Reflection.MethodInfo m && m.DeclaringType == typeof(VRManager) && m.Name == nameof(VRManager.IsVREnabled)),
                "steam valves are left unnotched only when the game runs in VR");
            var vrRotary = (DV.CabControls.Spec.Rotary)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Rotary));
            var vrLever = (DV.CabControls.Spec.Lever)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Lever));
            vrRotary.useSteppedJoint = true; vrRotary.notches = 3; vrRotary.scrollWheelUseSpringRotation = true;
            vrLever.useSteppedJoint = true; vrLever.steppedValueUpdate = true; vrLever.notches = 3;
            RealisticFiring.Visuals.SpringFollowsHand.Unnotch(vrRotary);
            RealisticFiring.Visuals.SpringFollowsHand.Unnotch(vrLever);
            Check(!vrRotary.useSteppedJoint && vrRotary.notches == 3 && vrRotary.scrollWheelUseSpringRotation
                  && !vrLever.useSteppedJoint && !vrLever.steppedValueUpdate && vrLever.notches == 3,
                "a steam valve left unnotched for a VR hand keeps its three notches for its names and its wheel");
            bool CallsAny(System.Reflection.MethodBase method, string name) => PatchProcessor.GetOriginalInstructions(method)
                .Any(i => i.operand is System.Reflection.MethodInfo m && m.DeclaringType == hand && m.Name == name);
            int CountCalls(System.Reflection.MethodBase method, string name) => PatchProcessor.GetOriginalInstructions(method)
                .Count(i => i.operand is System.Reflection.MethodInfo m && m.DeclaringType == hand && m.Name == name);
            var steamCab = typeof(RealisticFiring.Visuals.InjectorSteamCab);
            var notchHandles = steamCab.GetMethod("NotchSteamHandles", BindingFlags.Public | BindingFlags.Static);
            var attach = steamCab.GetMethod("Attach", BindingFlags.Public | BindingFlags.Static);
            var build = steamCab.GetMethod("Build", hidden);
            Check(CountCalls(notchHandles, "Unnotch") == 2 && CallsAny(notchHandles, "get_HandsTurnByForce"),
                "an engine's own injector steam handles (the 8F's and 4F's), wheel or lever, are left unnotched for a VR hand");
            Check(CallsAny(attach, "HoldNotched") && CallsAny(attach, "get_HandsTurnByForce"),
                "an engine's own injector steam handles follow a VR hand and settle at their notch when let go");
            var bindSteam = steamCab.GetMethod("BindSteam", hidden);
            var setup = PatchProcessor.GetOriginalInstructions(build).Select(i => i.operand).OfType<MethodInfo>()
                .Where(m => m == bindSteam || m.Name == "SetActive").Select(m => m.Name);
            Check(CallsAny(build, "get_HandsTurnByForce") && CallsAny(bindSteam, "Unnotch") && CallsAny(bindSteam, "HoldNotched")
                  && setup.SequenceEqual(new[] { "SetActive", "BindSteam", "SetActive", "BindSteam", "SetActive" }),
                "both measured and automatic injector mounts configure VR hand movement before waking the lever");
            var holdNotched = hand.GetMethod("HoldNotched", hidden);
            var setsScroll = PatchProcessor.GetOriginalInstructions(holdNotched)
                .Where(i => i.operand is FieldInfo f && f.DeclaringType == typeof(NotchScroll)).Select(i => ((FieldInfo)i.operand).Name).ToList();
            Check(setsScroll.Contains(nameof(NotchScroll.ContinuousValue)) && setsScroll.Contains(nameof(NotchScroll.DirectionalPresets))
                  && PatchProcessor.GetOriginalInstructions(holdNotched).Any(i => i.operand is FieldInfo f && f.Name == "Settle"),
                "a VR-held steam valve turns notch to notch by its wheel, keeps its setting, and settles when let go");
            var rotaryPrefix = typeof(NotchScroll).Assembly.GetType("RealisticFiring.Patches.NotchScrollPatch")
                ?.GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
            Check(rotaryPrefix != null && PatchProcessor.GetOriginalInstructions(rotaryPrefix)
                      .Any(i => i.operand is FieldInfo f && f.Name == nameof(NotchScroll.ContinuousValue)),
                "an unnotched steam wheel's scroll release keeps its setting rather than returning to its start");
            // The game's reasons: a lever decides at waking whether it reads its
            // angle, and an unstepped rotary's scroll release returns it to its start.
            var leverWakes = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(DV.CabControls.LeverBase), "OnEnable"))
                .Where(i => i.operand is FieldInfo f).Select(i => ((FieldInfo)i.operand).Name).ToList();
            Check(leverWakes.Contains("useSteppedJoint") && leverWakes.Contains("steppedValueUpdate"),
                "the game's lever reads whether it steps as it wakes (so the added steam lever is set up switched off)");
            var rotaryRelease = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(DV.CabControls.RotaryBase), "Scroll"))
                .Where(i => i.operand is FieldInfo f).Select(i => ((FieldInfo)i.operand).Name).ToList();
            Check(rotaryRelease.Contains("useSteppedJoint") && rotaryRelease.Contains("jointStartingPos"),
                "the game's unstepped rotary returns to its start on scroll release (so the patch keeps a VR-held valve's setting)");
            // The stoker engine's valve regeared to two full turns (720° in 100 steps of 1%):
            // the Hudson's and QJ's wheel, the FEF-3's and S282's, the S484's, as their cabs have them.
            foreach (var cabNotches in new[] { 11, 21, 37 })
                foreach (var flipped in new[] { false, true })
                {
                    var valve = (DV.CabControls.Spec.Rotary)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Rotary));
                    valve.useLimits = valve.useSteppedJoint = true;
                    valve.notches = cabNotches; valve.jointLimitMax = 177f; valve.invertDirection = flipped;
                    var fits = RealisticFiring.Visuals.StokerValveTravel.Fits(valve);
                    RealisticFiring.Visuals.StokerValveTravel.Regear(valve);
                    Check(fits && valve.notches == 101 && !valve.useLimits && !valve.useSteppedJoint
                          && valve.invertDirection == flipped && valve.jointStartingPos == 0f
                          && !RealisticFiring.Visuals.StokerValveTravel.Fits(valve),
                        $"a {cabNotches}-step stoker wheel{(flipped ? ", inverted," : "")} unlocks for two full turns (720°) in 100 steps, once");
                }
            var twoWay = (DV.CabControls.Spec.Rotary)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Rotary));
            twoWay.useSteppedJoint = true; twoWay.notches = 11; twoWay.jointLimitMax = 177f;
            Check(!RealisticFiring.Visuals.StokerValveTravel.Fits(twoWay) && !RealisticFiring.Visuals.StokerValveTravel.Fits(null),
                "a wheel without stops is left as its maker has it");
            var continuousWater = (DV.CabControls.Spec.Rotary)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Rotary));
            continuousWater.useLimits = true; continuousWater.useSteppedJoint = false; continuousWater.jointLimitMin = -177f; continuousWater.jointLimitMax = 177f;
            var fitsWater = RealisticFiring.Visuals.StokerValveTravel.Fits(continuousWater);
            RealisticFiring.Visuals.StokerValveTravel.Regear(continuousWater);
            Check(fitsWater && continuousWater.notches == 101 && !continuousWater.useLimits && !RealisticFiring.Visuals.StokerValveTravel.Fits(continuousWater),
                "an unstepped limited injector water wheel (S282) unlocks for multi-turn travel, once");
            Check(AccessTools.Method(typeof(DV.CabControls.RotaryBase), "Awake") != null
                  && AccessTools.Method(typeof(DV.CabControls.RotaryBase), "OnEnable") != null
                  && AccessTools.Method(typeof(DV.CabControls.RotaryBase), "Initialize") != null
                  && AccessTools.Method(typeof(DV.CabControls.RotaryBase), "CheckValueChange") != null
                  && AccessTools.Method(typeof(DV.CabControls.RotaryBase), "AcceptSetValue") != null
                  && AccessTools.Method(typeof(DV.CabControls.RotaryBase), nameof(DV.CabControls.RotaryBase.Scroll)) != null
                  && AccessTools.Method(typeof(DV.CabControls.RotaryBase), nameof(DV.CabControls.RotaryBase.IsAtEnd)) != null
                  && AccessTools.Method(typeof(DV.CabControls.ControlImplBase), "RequestValueUpdate") != null
                  && AccessTools.Method(typeof(DV.Interaction.GrabHandlerHingeJoint), nameof(DV.Interaction.GrabHandlerHingeJoint.FeedValue)) != null
                  && AccessTools.Field(typeof(DV.CabControls.RotaryBase), "isInitialized") != null
                  && AccessTools.Field(typeof(DV.CabControls.RotaryBase), "diffThreshold") != null
                  && AccessTools.Field(typeof(DV.CabControls.RotaryBase), "hj") != null
                  && AccessTools.Field(typeof(DV.CabControls.RotaryBase), "hjaf") != null
                  && AccessTools.Field(typeof(DV.CabControls.RotaryBase), "rb") != null
                  && AccessTools.Field(typeof(DV.CabControls.RotaryBase), "initialLocalRotation") != null
                  && AccessTools.Field(typeof(LeverAudio), "minAngle") != null
                  && AccessTools.Field(typeof(LeverAudio), "maxAngle") != null,
                "every RotaryBase, ControlImplBase, GrabHandlerHingeJoint, and LeverAudio member patched by two-turn stoker travel is present");
            var settled = true;
            for (var v = 0f; v <= 1.0001f; v += 0.01f)
                settled &= InjectorValves.Position(RealisticFiring.Core.InjectorSpec.SteamNotch(v)) == InjectorValves.Position(v)
                           && InjectorValves.Notches[UnityEngine.Mathf.RoundToInt(2f * RealisticFiring.Core.InjectorSpec.SteamNotch(v))] == InjectorValves.Position(v);
            Check(settled, "a VR-held steam valve settles at the notch its hover and the injector already read it as");

            // Wood and rags in VR (SeanJAnimations and Blaze221, Nexus,
            // 2026-11-12), by the game's own rule (ItemVRTK.Setup): an item is
            // usable in a VR hand unless its use is None or OneShotNonVROnly.
            bool UsableInVr(DV.CabControls.Spec.ItemUseApproach use) =>
                use != DV.CabControls.Spec.ItemUseApproach.None && use != DV.CabControls.Spec.ItemUseApproach.OneShotNonVROnly;
            var kinds = (RealisticFiring.Items.StartingFuelKind[])Enum.GetValues(typeof(RealisticFiring.Items.StartingFuelKind));
            var grabs = kinds.ToDictionary(k => k, RealisticFiring.Items.FireStartingItems.VrGrab);
            var containers = kinds.Where(RealisticFiring.Items.FireStartingItems.IsContainer).ToList();
            var pieces = kinds.Where(k => !RealisticFiring.Items.FireStartingItems.IsContainer(k)).ToList();
            Check(containers.Count == 2 && containers.All(k => UsableInVr(grabs[k].Use)),
                "a crate or tin held in a VR hand can be used, to put a piece on top");
            Check(pieces.All(k => !UsableInVr(grabs[k].Use)), "a loose piece's use (laying by the door) stays desktop-only");
            Check(kinds.All(k => grabs[k].Attach == DV.CabControls.Spec.ItemControllerAttachMethod.ReparentToController),
                "each is carried in one hand, as the game's crates are, not as the shovel's two-handed pole");
            Check(pieces.All(p => containers.All(c => grabs[p].Priority > grabs[c].Priority)),
                "a loose piece outranks a crate or tin for a VR hand touching both");
        }

        private static void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }
    }

    internal static class PatchProbe
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static int Target() => 1;
    }

    [HarmonyLib.HarmonyPatch(typeof(PatchProbe), "NoSuchMethod")]
    internal static class BrokenProbePatch
    {
        private static void Postfix()
        {
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(PatchProbe), nameof(PatchProbe.Target))]
    internal static class GoodProbePatch
    {
        private static void Postfix(ref int __result) => __result = 2;
    }
}
