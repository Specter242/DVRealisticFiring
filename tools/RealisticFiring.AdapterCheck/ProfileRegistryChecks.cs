using System;
using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Shed;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// Verifies the unified <see cref="LocomotiveProfiles"/> registry:
    /// complete coverage of supported locomotives and tenders, shared profile
    /// instances for multi-livery aliases, exclusion of stock-only types, and
    /// consistency across every migrated simulation, shed, and cab consumer.
    /// </summary>
    internal static class ProfileRegistryChecks
    {
        private static readonly string[] ExpectedCoal =
        {
            "LocoS282A", "LocoS060", "Jk3A", "S464-730", "S484-840A", "FEF-3",
            "em_lms_8f_loc_black", "em_lms_8f_loc_grey",
            "em_fowler_4f_44422", "em_fowler_4f_4027",
            "S2102-870", "S2102-720",
            "S260N-580A", "S040N-270", "S0440NG-890", "S440NCF-400A",
        };

        private static readonly string[] ExpectedNonCoal =
        {
            "A.T.&S.F. 2901-A", "GWI40xx", "GWI_Manor",
        };

        private static readonly string[] ExcludedTypes = { "S040F", "S484-841A" };

        internal static void Run(Action<bool, string> check)
        {
            var expectedAll = new HashSet<string>(ExpectedCoal.Concat(ExpectedNonCoal));
            check(expectedAll.SetEquals(LocomotiveProfiles.ListedLiveries) && LocomotiveProfiles.ListedLiveries.Count == expectedAll.Count,
                $"LocomotiveProfiles lists all {expectedAll.Count} supported locomotive liveries");
            check(new HashSet<string>(ExpectedCoal).SetEquals(LocomotiveProfiles.CoalLiveries) && FireboxRegistry.SupportedLiveries.Count == ExpectedCoal.Length
                  && FireboxRegistry.SupportedLiveries.All(LocomotiveProfiles.CoalLiveries.Contains),
                $"FireboxRegistry.SupportedLiveries matches all {ExpectedCoal.Length} coal liveries from LocomotiveProfiles");
            check(LocomotiveProfiles.All.All(p => !string.IsNullOrEmpty(p.Id) && p.Liveries != null && p.Liveries.Length > 0)
                  && LocomotiveProfiles.All.SelectMany(p => p.Liveries).Count() == LocomotiveProfiles.ListedLiveries.Count,
                "every LocomotiveProfile has a non-empty Id and unique livery list");

            // Multi-livery aliases resolve to the exact same profile instance.
            check(ReferenceEquals(LocomotiveProfiles.For("em_lms_8f_loc_black"), LocomotiveProfiles.For("em_lms_8f_loc_grey"))
                  && ReferenceEquals(LocomotiveProfiles.For("em_fowler_4f_44422"), LocomotiveProfiles.For("em_fowler_4f_4027"))
                  && ReferenceEquals(LocomotiveProfiles.For("GWI40xx"), LocomotiveProfiles.For("GWI_Manor")),
                "multi-livery aliases (8F, 4F, GWI) share identical LocomotiveProfile instances");
            check(LocomotiveProfiles.TryGetTender("em_lms_stanier_tender_1_black", out var blackTender)
                  && LocomotiveProfiles.TryGetTender("em_lms_stanier_tender_1_grey", out var greyTender)
                  && ReferenceEquals(blackTender, greyTender) && blackTender.HasWaterValves
                  && blackTender.WaterValveHandles.Length == 2 && blackTender.WaterValveTravel > 0f,
                "Stanier tender liveries share one TenderProfile with two water valve handles");

            // Excluded types stay completely out of the registry and LeftStock.
            foreach (var excluded in ExcludedTypes)
            {
                check(!LocomotiveProfiles.Contains(excluded) && !FireboxRegistry.SupportedLiveries.Contains(excluded)
                      && !LeftStock.Listed(excluded) && LeftStock.Is(excluded, excluded, unlistedToo: true),
                    $"excluded type '{excluded}' is absent from LocomotiveProfiles and stays stock even with unlistedToo");
            }
            check(expectedAll.All(LeftStock.Listed) && !LeftStock.Listed("UnlistedLoco"),
                "LeftStock.Listed matches LocomotiveProfiles.Contains");

            // Consumers read cleanly from LocomotiveProfiles without drift.
            check(BoilerFit.TryBurnTime("S464-730", 100f, 0.7f, oil: false, out var j3Burn) && j3Burn > 0f
                  && BoilerFit.TryBurnTime("A.T.&S.F. 2901-A", 100f, 0.7f, oil: true, out var sfBurn) && sfBurn > 0f
                  && !BoilerFit.TryBurnTime("LocoS282A", 100f, 0.7f, oil: false, out _),
                "BoilerFit resolves prototype evaporation from LocomotiveProfiles");

            check(BlowerFit.TryGetDraft("FEF-3", out var fefDraft) && fefDraft.MaxBlower == 0.85f && fefDraft.Natural == 0.9f
                  && !BlowerFit.TryGetDraft("GWI40xx", out _),
                "BlowerFit resolves blower/natural draft specs from LocomotiveProfiles");

            check(SafetyValveFit.TryGetFit("em_lms_8f_loc_black", out var v8f) && v8f.Lift == 16.5f && v8f.Capacity == 4f
                  && SafetyValveFit.TryGetFit("S2102-870", out var vQj) && vQj.Lift == 17.3f && vQj.Capacity == 7.5f
                  && !SafetyValveFit.TryGetFit("GWI40xx", out _),
                "SafetyValveFit resolves lifts and capacities from LocomotiveProfiles");

            // Blowdown rates (tracker item 79): only the S282 and the 8F are fitted, each in the 1 to 1.5 %-a-second band.
            var blowdowns = LocomotiveProfiles.All.Where(p => p.Blowdown.HasValue).ToList();
            check(blowdowns.Select(p => p.Id).OrderBy(id => id).SequenceEqual(new[] { "LocoS282A", "em_lms_8f_loc_black" }.OrderBy(id => id))
                  && LocomotiveProfiles.For("LocoS282A").Blowdown?.Rate == 60f
                  && LocomotiveProfiles.For("em_lms_8f_loc_grey").Blowdown?.Rate == 30f
                  && blowdowns.All(p => BlowdownSizing.InBand(p.Blowdown.Value.Rate, p.Blowdown.Value.CabGlassMass)),
                "only the S282 (60 kg/s) and the 8F (30 kg/s) fit a blowdown, each taking 1 to 1.5 % of its glass a second");
            LocoSim.Implementations.Boiler Boiler() => (LocoSim.Implementations.Boiler)new LocoSim.Definitions.BoilerDefinition
            {
                ID = "boiler", diameter = 1.7f, length = 8.8f, spawnPressure = 12f, spawnWaterLevel = 12000f,
                safetyValveOpeningPressure = 15f, safetyValveClosingPressure = 14.8f,
                crownSheetNormalizedWaterLevel = 0.6f, steamOutletNormalizedWaterLevel = 0.98f, maxBlowdownRate = 100f,
            }.InstantiateImplementation();
            float Rate(LocoSim.Implementations.Boiler b) =>
                (float)HarmonyLib.AccessTools.Field(typeof(LocoSim.Implementations.Boiler), "maxBlowdownRate").GetValue(b);
            var s282Boiler = Boiler();
            var eightBoiler = Boiler();
            var s060Boiler = Boiler();
            var unlisted = Boiler();
            check(BoilerWaterRig.FitBlowdown(s282Boiler, "LocoS282A") == 100f && Rate(s282Boiler) == 60f
                  && BoilerWaterRig.FitBlowdown(eightBoiler, "em_lms_8f_loc_grey") == 100f && Rate(eightBoiler) == 30f
                  && BoilerWaterRig.FitBlowdown(s060Boiler, "LocoS060") == null && Rate(s060Boiler) == 100f
                  && BoilerWaterRig.FitBlowdown(unlisted, "UnlistedLoco") == null && Rate(unlisted) == 100f
                  && BoilerWaterRig.FitBlowdown(null, "LocoS282A") == null,
                "the boiler water's setup fits the S282's and 8F's blowdown and leaves every other boiler's at its maker's");

            check(EngineSteamPath.TryFit("LocoS282A", 300f, 6f, out var s282Path)
                  && s282Path.Regulator == RegulatorLocation.BeforeSuperheater && s282Path.PipeVolume == 300
                  && EngineSteamPath.TryFit("S464-730", 500f, 10f, out var j3Path)
                  && j3Path.Regulator == RegulatorLocation.AfterSuperheater && j3Path.PipeVolume == 600
                  && EngineSteamPath.SaturatedPath("LocoS060") && EngineSteamPath.SaturatedPath("S440NCF-400A")
                  && !EngineSteamPath.SaturatedPath("LocoS282A"),
                "EngineSteamPath reads superheated and saturated steam paths from LocomotiveProfiles");

            check(FireboxCharacters.ForLivery("LocoS282A").ArchLength == 1f
                  && FireboxCharacters.ForLivery("LocoS282A").Jets != null
                  && FireboxCharacters.ForLivery("S2102-870").PrototypeGrateArea == 6.8f
                  && FireboxCharacters.ForLivery("S464-730").StokerLumpsLeft == 0.1f,
                "FireboxCharacters reads per-locomotive fireboxes from LocomotiveProfiles");

            check(DriftingFittings.Upgradable("LocoS282A") && DriftingFittings.Upgradable("LocoS060")
                  && !DriftingFittings.Upgradable("S464-730")
                  && DriftingFittings.MayHave("A.T.&S.F. 2901-A") && DriftingFittings.MayHave("em_lms_8f_loc_black")
                  && !DriftingFittings.MayHave("Jk3A") && DriftingFittings.CanHaveValve("LocoS282A")
                  && !DriftingFittings.CanHaveValve("A.T.&S.F. 2901-A"),
                "DriftingFittings reads upgradable and prototype fittings from LocomotiveProfiles");

            check(AutoFireDoorFit.Prototype.Count == 4
                  && AutoFireDoorFit.Prototype.Contains("S464-730")
                  && AutoFireDoorFit.Prototype.Contains("FEF-3")
                  && AutoFireDoorFit.Prototype.Contains("S484-840A")
                  && AutoFireDoorFit.Prototype.Contains("S2102-870"),
                "AutoFireDoorFit.Prototype derives all 4 prototype auto-door liveries from LocomotiveProfiles");

            check(InjectorRig.HasTwoValveGraph("Jk3A") && InjectorRig.HasTwoValveGraph("em_lms_8f_loc_black")
                  && InjectorRig.HasTwoValveGraph("em_fowler_4f_44422") && !InjectorRig.HasTwoValveGraph("LocoS282A")
                  && InjectorValves.OwnLeverIsSteam("em_lms_8f_loc_grey") && InjectorValves.OwnLeverIsSteam("em_fowler_4f_4027")
                  && !InjectorValves.OwnLeverIsSteam("LocoS282A")
                  && InjectorValves.Lifting("LocoS282A") && InjectorValves.Lifting("Jk3A")
                  && !InjectorValves.Lifting("LocoS060") && !InjectorValves.Lifting("S464-730"),
                "InjectorRig and InjectorValves read two-valve graphs, lever roles, and lifting flags from LocomotiveProfiles");

            var tank = LocomotiveProfiles.For("LocoS060");
            check(tank.Injector.HasSteamValves && !tank.Injector.OwnLeverIsSteam
                  && tank.Cab.InjectorSteamMount is { } mount && tank.Cab.InjectorSteamSeat == null
                  && mount.Pivot.z < -1.8984f && mount.Plate.z < 0f && mount.Plate.y < -.03f,
                "S060 mounts its steam lever outside the shared backhead with the plate below the hub");

            check(TryCockRig.Fits("LocoS282A") && TryCockRig.Fits("LocoS060") && !TryCockRig.Fits("Jk3A")
                  && FiringFrame.Reversed("S440NCF-400A") && !FiringFrame.Reversed("LocoS282A"),
                "TryCockRig and FiringFrame read from LocomotiveProfiles");

            check(ExpectedCoal.All(l => FireholeOpening.TryHole(l, out _))
                  && ExpectedCoal.All(l => AshpanLever.TrySeat(l, out _))
                  && ShedConnections.HasBlowerConnection("LocoS282A")
                  && !ShedConnections.HasBlowerConnection("em_lms_8f_loc_black")
                  && !ShedConnections.HasBlowerConnection("S040N-270")
                  && !ShedConnections.HasBlowerConnection("S440NCF-400A")
                  && ShedConnections.HasBlowerConnection("UnlistedLoco")
                  && !ShedConnections.HasWaterConnection("S040N-270")
                  && ShedConnections.HasWaterConnection("em_lms_8f_loc_black")
                  && ShedConnections.HasWaterConnection("UnlistedLoco"),
                "FireholeOpening, AshpanLever, and ShedConnections read seats and exclusions from LocomotiveProfiles");

            var jk = LocomotiveProfiles.For("Jk3A");
            var water = CabWaterRegulators.InPlaceFor("Jk3A");
            // Both ends of the short JK3 1.0.1 lever must stay inside the grip as it turns.
            bool CoversLever(Vector3 pivot, float side)
            {
                bool Inside(Vector3 offset) => Math.Abs(offset.x) <= water.Reach
                    && offset.y * offset.y + offset.z * offset.z <= water.Reach * water.Reach;
                return Math.Abs(pivot.y - 2.13711f) < .0001f && Math.Abs(pivot.z + 2.601065f) < .0001f
                    && Inside(pivot - new Vector3(.600f * side, 2.137f, -2.601f))
                    && Inside(pivot - new Vector3(.529f * side, 2.168f, -2.635f));
            }
            check(CompactCabFittings.Fits("Jk3A") && jk.Cab.AshpanNoHanger
                  && jk.Cab.AshpanPull == new Vector3(-.86f, 1.01f, -.87f)
                  && jk.Injector.Lifting && jk.Injector.HasSteamValves && InjectorValves.OwnLeverIsSteam("Jk3A")
                  && InjectorValves.For(0, "Jk3A").Id == "rfInjectorWater" && InjectorValves.For(1, "Jk3A").Id == "rfInjectorWater2"
                  && water != null && water.RotaryPath == "Left/Blower/C_Blower"
                  && CoversLever(water.Left, -1f) && CoversLever(water.Right, 1f) && water.Axis == Vector3.left && water.Turn == 118f
                  && jk.Cab.InjectorSteamSeat == null
                  && DropGrateCab.SeatFor("Jk3A") == new Vector3(-.192f, 0f, -.369f)
                  && !DriftingFittings.CanHaveValve("Jk3A"),
                "JK3 keeps the native steam handles, separate injector water levers and bare ashpan pull");
            // Give each triangle its ordinal as all three indices. The two handles
            // and the fixed fittings must partition every corner exactly once.
            var indices = new ushort[Jk3WaterLevers.TriangleCount * 3];
            for (var i = 0; i < indices.Length; i++)
                indices[i] = (ushort)(i / 3);
            var bytes = new byte[indices.Length * sizeof(ushort)];
            Buffer.BlockCopy(indices, 0, bytes, 0, bytes.Length);
            var pieces = Jk3WaterLevers.Split(bytes);
            check(pieces.Left.Count == 364 * 3 && pieces.Right.Count == 364 * 3
                  && pieces.Left.First() == 30167 && pieces.Right.First() == 29831
                  && pieces.Fixed.Concat(pieces.Left).Concat(pieces.Right).OrderBy(i => i).SequenceEqual(indices.Select(i => (int)i)),
                "JK3 separates both original water levers without omitting or doubling any cab triangles");
            foreach (var id in new[] { "em_lms_8f_loc_black", "em_lms_8f_loc_grey" })
            {
                var cab = LocomotiveProfiles.For(id).Cab;
                check(cab.CompactCab?.WaterBase == true && cab.AshpanNoHanger
                      && cab.AshpanPull == new Vector3(-1f, 1.42f, -2.39f)
                      && DropGrateCab.SeatFor(id) == new Vector3(-.341f, 0f, -.274f)
                      && cab.WaterRegulatorMesh == ("CAB.113", 354f, 150f)
                      && InjectorValves.OwnLeverIsSteam(id) && !DriftingFittings.CanHaveValve(id),
                    id + " keeps the native steam handles, under-seat regulators and inboard drop grate");
            }
            check(LocomotiveProfiles.ListedLiveries.Count(CompactCabFittings.Fits) == 5
                  && CompactCabFittings.GrateTravel == 18f,
                "Only JK3 and the 8F and 4F liveries use the measured compact drop-grate sweep");

            check(DropGrateCab.SeatFor("S440NCF-400A") == new Vector3(0f, 0f, 0.3f)
                  && FeedPumpCab.SpotFor("LocoS282A").ValveInCar == new Vector3(-0.46f, 2.9f, 0.06f)
                  && InjectorSteamCab.OnSide("S440NCF-400A") && !InjectorSteamCab.OnSide("LocoS282A")
                  && CabWaterRegulators.CutFromMesh("em_lms_8f_loc_black")
                  && LocomotiveProfiles.For("em_fowler_4f_44422").Cab.RightWaterWheel?.Name == "Valve (OOU)"
                  && FeedPumpCab.SpotFor("S464-730").ValveInCar == new Vector3(-1.1638f, 3.217f, 0.0438f)
                  && FeedPumpCab.SpotFor("S464-730").Gauge == new Vector2(0.12f, 0f)
                  && StokerCab.LeverMoveFor("S464-730") == Vector3.zero
                  && StokerCab.PlacementFor("S464-730").Turn == 8f
                  && StokerCab.LeverMoveFor("LocoS282A") == new Vector3(0f, 0f, -0.3f)
                  && QjStokerCab.StokerSeatFor(QjStokerCab.Livery) == new Vector3(0.12f, 0.17f, 0.012f)
                  && PlainFireboxWalls.Tones.ContainsKey("S2102-720") && PlainFireboxWalls.Tones.Count == 1,
                "cab visual placements and PlainFireboxWalls.Tones read consistently from LocomotiveProfiles");

            check(LocomotiveProfiles.For("LocoS282A").Cab.JetsValveSeat.HasValue
                  && LocomotiveProfiles.For("LocoS060").Cab.JetsValveOwnHandle
                  && LocomotiveProfiles.For("LocoS282A").Cab.DriftingValveSeat.HasValue
                  && LocomotiveProfiles.For("LocoS060").Cab.DriftingValveOwnHandle
                  && LocomotiveProfiles.For("LocoS282A").Cab.BoosterCarSeat == new Vector3(1.45f, 1.60f, -0.24f)
                  && LocomotiveProfiles.For("S464-730").Cab.BoosterCarSeat == new Vector3(1.54728f, 2.16595f, -0.4162f)
                  && LocomotiveProfiles.For("S464-730").Cab.BoosterPlacement == new Vector3(-26f, 15f, 0f)
                  && LocomotiveProfiles.For("LocoS282A").Cab.BrickArch.HasValue
                  && LocomotiveProfiles.For("LocoS060").Cab.BrickArch.HasValue
                  && LocomotiveProfiles.For("LocoS060").Cab.FireboxLightGain == 1.6f
                  && LocomotiveProfiles.For("A.T.&S.F. 2901-A").Cab.OilBurnerLooseWheels != null
                  && LocomotiveProfiles.For("A.T.&S.F. 2901-A").Cab.OilBurnerLooseWheels.Count == 2,
                "Jets, DriftingValve, Booster, BrickArch, FireboxLightGain, and OilBurner cab metadata live in LocomotiveProfiles");

            // Profile completeness invariants across every registered locomotive.
            var coalProfiles = LocomotiveProfiles.All.Where(p => p.CoalFirebox).ToList();
            check(coalProfiles.All(p => p.Firebox != null && p.Blower.HasValue && p.SafetyValve.HasValue
                                        && p.Injector != null && p.Injector.PeriodDelivery > 0f
                                        && p.Firehole.HasValue && p.Cab.AshpanPull.HasValue),
                "every coal-fired LocomotiveProfile defines firebox, blower, safety valve, injector delivery, firehole, and ashpan pull");

            var oilProfiles = LocomotiveProfiles.All.Where(p => p.OilFirebox).ToList();
            var chuffHost = new FiringChuffHost();
            check(oilProfiles.Count > 0 && oilProfiles.All(p => !p.CoalFirebox && p.Blower.HasValue && p.SafetyValve.HasValue
                                                                && p.Injector != null && p.Injector.PeriodDelivery > 0f
                                                                && p.Liveries.All(chuffHost.Voices)),
                "every oil-fired LocomotiveProfile defines blower, safety valve, injector delivery, and chuff voicing");

            check(LocomotiveProfiles.All.Where(p => p.Liveries.Any(UpgradeKeys.IsEligibleLivery))
                      .All(p => !string.IsNullOrEmpty(p.ShortName) && p.Cab.Speedometer != null && p.Cab.JetTubes != null
                                && p.Cab.DropGrateSocket.HasValue),
                "every upgrade-eligible LocomotiveProfile defines ShortName, Speedometer cuts, JetTubes layout, and DropGrateSocket");

            check(LocomotiveProfiles.All.Where(p => p.RetrofitStoker)
                      .All(p => p.Cab.StokerManifold.HasValue && !string.IsNullOrEmpty(p.Cab.StokerAnchorPort)),
                "every stoker-retrofit LocomotiveProfile defines StokerManifold and StokerAnchorPort");

            check(LocomotiveProfiles.All.Where(p => p.Cab.CompactCab.HasValue)
                      .All(p => p.Cab.CompactCab.Value.Deck > 0f && p.Cab.CompactCab.Value.SideFrame < 0f),
                "every CompactCabSpec has a positive deck height and negative left side-frame coordinate");

            check(LocomotiveProfiles.All.Where(p => p.Cab.PressureGaugeFix.HasValue)
                      .All(p => p.Cab.PressureGaugeFix.Value.MaxAbsBar > 1f
                                && (p.Cab.PressureGaugeFix.Value.Boiler || p.Cab.PressureGaugeFix.Value.Chest)),
                "every PressureGaugeFixSpec targets at least one gauge with a valid absolute max bar");

            check(LocomotiveProfiles.All.Where(p => p.Cab.StokerModel.HasValue)
                      .All(p => p.Cab.StokerModel.Value.UsesQjBank || !string.IsNullOrEmpty(p.Cab.StokerModel.Value.File)),
                "every StokerManifoldModelSpec specifies either a manifold JSON file or UsesQjBank");

            bool FittingValid(ModeledFitting? mf) =>
                !mf.HasValue || (mf.Value.Source != FittingModelSource.None && !string.IsNullOrEmpty(mf.Value.Key));
            check(LocomotiveProfiles.All.Where(p => p.Cab.Fittings != null)
                      .All(p => FittingValid(p.Cab.Fittings.Jets) && FittingValid(p.Cab.Fittings.Drifting)
                                && FittingValid(p.Cab.Fittings.Booster) && FittingValid(p.Cab.Fittings.FeedPump)
                                && FittingValid(p.Cab.Fittings.FeedPumpTwoPerson) && FittingValid(p.Cab.Fittings.FeedPumpTwoPersonFloor)
                                && FittingValid(p.Cab.Fittings.FeedPumpLeverGauge) && FittingValid(p.Cab.Fittings.DropGrate)
                                && FittingValid(p.Cab.Fittings.Ashpan) && FittingValid(p.Cab.Fittings.InjectorSteam)
                                && FittingValid(p.Cab.Fittings.InjectorWheel) && FittingValid(p.Cab.Fittings.OilHeader)
                                && FittingValid(p.Cab.Fittings.FloorLeverPedestal)),
                "every configured ModeledFitting names both a model source and a non-empty key");

            check(LocomotiveProfiles.All.Where(p => p.Cab.Speedometer != null)
                      .All(p =>
                      {
                          var s = p.Cab.Speedometer;
                          return !string.IsNullOrEmpty(s.CabPath) && !string.IsNullOrEmpty(s.DialPath)
                                 && !string.IsNullOrEmpty(s.GlassName) && !string.IsNullOrEmpty(s.NeedleName)
                                 && !string.IsNullOrEmpty(s.LabelPath)
                                 && s.Cab.VertexCount > 0 && s.Cab.ExpectedRemoved > 0 && s.Cab.Ranges?.Length > 0
                                 && s.Dial.VertexCount > 0 && s.Dial.ExpectedRemoved > 0 && s.Dial.Ranges?.Length > 0
                                 && s.Glass.VertexCount > 0 && s.Glass.ExpectedRemoved > 0 && s.Glass.Ranges?.Length > 0;
                      }),
                "every SpeedometerCabSpec defines non-empty paths and vertex cut ranges for cab, dial, and glass");

            check(LocomotiveProfiles.All.Where(p => p.Cab.JetTubes != null)
                      .All(p =>
                      {
                          var j = p.Cab.JetTubes;
                          return !string.IsNullOrEmpty(j.Mesh) && j.Radius > 0f && j.Jets?.Length > 0
                                 && j.Sheets != null && j.Sheets.YDoor?.Length > 0
                                 && j.Sheets.YDoor.Length == j.Sheets.YFront?.Length
                                 && j.Sheets.YDoor.Length == j.Sheets.X?.Length
                                 && j.Sheets.At(1f, 2f, j.Sheets.ZDoor) > 0f;
                      }),
                "every JetTubeLayout defines its mesh, positive bore radius, jet coordinates, and matching side-sheet arrays");
        }
    }
}
