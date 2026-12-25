using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;
using RealisticFiring.Patches;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// Failure containment (audit 2026-11-09): the game's private fields the
    /// mod binds are all there; a class that binds one that is gone is found
    /// before anything is patched and its patch left off; and a step that
    /// throws is ended by its guard, logged once, and counted.
    /// </summary>
    internal static class ContainmentChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            var types = AccessTools.GetTypesFromAssembly(typeof(Main).Assembly);
            var unbound = GameMembers.Unbound(types);
            check(unbound.Count == 0, "every private game field the mod binds is in the installed game" +
                                      (unbound.Count > 0 ? $" (not: {string.Join("; ", unbound.Select(p => $"{p.Key.Name}: {p.Value}"))})" : ""));

            var probes = GameMembers.Unbound(new[] { typeof(UnboundProbe), typeof(BoundProbe), typeof(UnboundProbe.Inner) });
            check(probes.Count == 1 && probes.ContainsKey(typeof(UnboundProbe)),
                "a class that binds a field the game no longer has is found at load, and one whose fields are there is not");
            check(GameMembers.Within(typeof(UnboundProbe.Inner), probes.Keys) && !GameMembers.Within(typeof(BoundProbe), probes.Keys)
                  && GameMembers.Essential(typeof(Sim.InjectorRig)) && !GameMembers.Essential(typeof(LeverFeelPatch)) && !GameMembers.Essential(typeof(Visuals.FlueSandBox)),
                "a missing field under the simulation keeps the mod off whole; under a control's feel or a cab fitting, only that");

            // Unlisted steam locos stay stock unless the player asks (audit 2026-11-09).
            var listed = new[] { "LocoS282A", "LocoS060", "Jk3A", "S464-730", "S484-840A", "FEF-3", "em_lms_8f_loc_black", "em_fowler_4f_44422", "em_fowler_4f_4027", "S2102-870", "A.T.&S.F. 2901-A", "GWI40xx", "GWI_Manor" };
            check(listed.All(l => !Sim.LeftStock.Is(l, null, false)) && Sim.LeftStock.Is("SomeNewEngine", "SomeNewType", false)
                  && !Sim.LeftStock.Is("SomeNewEngine", "SomeNewType", true)
                  && Sim.LeftStock.Is("S484-841A", null, true) && Sim.LeftStock.Is("AnyPaint", "S040F", true),
                "a steam loco the mod does not list is left stock unless the player's setting asks; the listed ones are not, and the two left out stay out either way");

            // A coupling in the hand is told where it goes, from where the
            // connection sits on the engine (the S282's blower fitting is low
            // on the left of the smokebox; a water connection sits by the cab).
            // The smokebox's own side there, read from the stock body's mesh: 0.810 m out, facing 17 degrees down (#295).
            var over = Shed.ShedConnections.OverSecondPump;
            check(Math.Abs(over.At.x + 0.810f) < 0.01f && over.At.y > 2.3f && Math.Abs(over.Down - 17f) < 1f && Math.Abs(over.Out) < 0.01f,
                "the S282's blower connection over its second air pump is seated on the smokebox, not off the car's box collider");
            check(Shed.ShedConnections.Describe(new UnityEngine.Vector3(-1.2f, 1.1f, 8f), 11f) == "low on the left side, toward the front"
                  && Shed.ShedConnections.Describe(new UnityEngine.Vector3(1.3f, 2f, -7f), 11f) == "on the right side, toward the rear"
                  && Shed.ShedConnections.Describe(new UnityEngine.Vector3(0f, 3f, 1f), 11f) == "high on the centerline, about the middle",
                "a hose's connection is described by its side, height, and end of the engine, for a player holding the coupling");

            const string id = "RealisticFiring.AdapterCheck.Containment";
            var harmony = new Harmony(id);
            try
            {
                var errors = new List<string>();
                var failed = Main.PatchEachClass(harmony, new[] { typeof(UnboundProbe.Inner), typeof(GoodProbePatch) }, errors.Add, probes.Keys);
                check(failed.Count == 1 && failed[0] == typeof(UnboundProbe.Inner).FullName && PatchProbe.Target() == 2,
                    "a patch inside a class with a missing game field is left off and named, and the next still applies");
                harmony.UnpatchAll(id);

                // #450: a core patch out leaves its part stock, and only its part; a fitting's leaves none.
                var savedSettings = Main.Settings;
                try
                {
                    Main.Settings = new Settings { RealisticCylinders = true };
                    var fitting = CorePatches.Note(new[] { typeof(CabRopePatch).FullName });
                    var on = Sim.EngineCylinders.Enabled && CorePatches.Fireboxes && CorePatches.Injectors;
                    var cylinders = CorePatches.Note(new[] { typeof(CylinderMeanTorquePatch).FullName });
                    var off = !Sim.EngineCylinders.Enabled && CorePatches.Fireboxes && CorePatches.Injectors;
                    CorePatches.Note(new string[0]);
                    var hosted = Session.From(new Settings()).CaptureHostGameplay(new Settings());
                    CorePatches.Note(new[] { typeof(StockOilBurnerPatch).FullName });
                    var oil = Session.From(new Settings());
                    var oilOff = !oil.RealisticOilBurners && !oil.S282OilBurner && !oil.S060OilBurner && oil.RealisticFireboxes && oil.RealisticInjectors;
                    CorePatches.Note(new[] { typeof(OilControlsPatch).FullName });
                    oilOff &= !Session.From(new Settings()).RealisticOilBurners;
                    CorePatches.Note(new[] { typeof(FireboxDefinitionPatch).FullName });
                    var coal = Session.From(new Settings());
                    var guest = Session.FromHost(hosted, null);
                    var coalOff = !coal.RealisticFireboxes && !coal.RealisticSmoke && !coal.RealisticOilBurners && !coal.S282OilBurner
                                  && !guest.RealisticFireboxes && !guest.RealisticOilBurners && !guest.S282OilBurner && guest.RealisticInjectors;
                    check(oilOff && coalOff, "with an oil burner's or the fireboxes' patch out no oil fire is built either, whatever the settings or a host say");
                    CorePatches.Note(new[] { typeof(SimControllerPatch).FullName });
                    var all = !CorePatches.Cylinders && !CorePatches.Fireboxes && !CorePatches.Injectors;
                    check(fitting == null && on && cylinders == "the cylinders" && off && all,
                        "a failed core patch leaves its own part of the simulation stock, and a failed fitting's leaves none");
                }
                finally
                {
                    Main.Settings = savedSettings;
                    CorePatches.Note(new string[0]);
                }
                CylinderCockLeakPatch.Transpiler(new[] { new CodeInstruction(System.Reflection.Emit.OpCodes.Ret) }).ToList();
                check(!CylinderCockLeakPatch.TakenOut, "an engine tick without the stock's cylinder-cock loss leaves the leaks to the stock too");

                errors.Clear();
                var guarded = TickGuard.Guarded(types).ToList();
                var unguarded = TickGuard.Install(harmony, types, errors.Add);
                check(unguarded.Count == 0 && guarded.Count >= 25 && guarded.Any(g => g.Type == typeof(Sim.RealisticFirebox) && g.Method == "Tick")
                      && guarded.Any(g => g.Type == typeof(Sim.RealisticStoker) && g.Method == "SetSaveStateData"),
                    $"the guard goes on all {guarded.Count} sim steps and save hooks, stock and the mod's own" +
                    (unguarded.Count > 0 ? $" (not on: {string.Join(", ", unguarded)}; {string.Join(" | ", errors)})" : ""));
                harmony.UnpatchAll(id);

                Faults.Reset();
                TickGuard.Install(harmony, new[] { (typeof(ThrowingStep), nameof(ThrowingStep.Tick)), (typeof(ThrowingStep), nameof(ThrowingStep.GetSaveStateData)) }, errors.Add);
                var escaped = 0;
                object saved = "unset";
                for (var i = 0; i < 5; i++)
                {
                    try { ThrowingStep.Tick(0.02f); }
                    catch (Exception) { escaped++; }
                }
                try { saved = ThrowingStep.GetSaveStateData(); }
                catch (Exception) { escaped++; }
                check(escaped == 0 && ThrowingStep.Ran == 6 && Faults.CountAt("ThrowingStep.Tick") == 5 && Faults.CountAt("ThrowingStep.GetSaveStateData") == 1 && saved == null && Faults.Places == 2,
                    $"a step that throws every tick is ended by its guard and counted ({Faults.CountAt("ThrowingStep.Tick")} of 5), and a save hook that throws returns nothing");
                // A step with a finalizer of its own, on an instance of a class derived from the one that declares it.
                TickGuard.Install(harmony, new[] { (typeof(ThrowingSim), nameof(ThrowingSim.SimulateInjector)) }, errors.Add);
                try { new DerivedThrowingSim().SimulateInjector(0.02f); }
                catch (Exception) { escaped++; }
                check(escaped == 0 && Faults.CountAt("ThrowingSim.SimulateInjector") == 1 && Faults.Places == 3,
                    "a step's own guard contains its failure and names the class that declares it");
                var steps = guarded.Where(g => !g.Method.EndsWith("SaveStateData")).ToList();
                check(steps.Count > 0 && steps.All(g => AccessTools.DeclaredMethod(typeof(TickGuard).GetNestedType("OfStep", System.Reflection.BindingFlags.NonPublic), g.Method) != null),
                    "every guarded sim step has a guard that allocates nothing while the step works");
                Faults.Report("ThrowingStep.Tick", null, new ArithmeticException("another"));
                check(Faults.Places == 3 && Faults.CountAt("ThrowingStep.Tick") == 6 && Faults.Summary().Contains("ArithmeticException, 1 times") && !Faults.Summary().Contains("another") && Faults.Summary().Split('\n').Length == 4,
                    "a different failure at the same place is kept apart, and a bug report lists each by its kind, without its message");
                // A car half built: the game gives it no number.
                var unnumbered = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(unnumbered, new IntPtr(1));
                var number = AccessTools.Field(typeof(TrainCar), "logicCar");
                var none = FormatterServices.GetUninitializedObject(number.FieldType);
                AccessTools.Field(number.FieldType, "ID").SetValue(none, "");
                number.SetValue(unnumbered, none);
                Faults.Report("a half-built car", unnumbered, new ArithmeticException());
                check(Faults.Summary().Contains("\n  a half-built car: "), "a failure on a car with no number is listed by its place alone");
                var installed = new Settings();
                installed.MoveOldKeys();
                installed.ApplyNewDefaults();
                check(BugReport.Changed(new Settings()) == "all as they come" && BugReport.Changed(installed) == "all as they come"
                      && BugReport.Changed(new Settings { ClinkerTendency = 0.3f, GiveFireIron = true, ToldFirstSteps = true }) == "ClinkerTendency=0.3",
                    "a bug report names the settings that were changed, and no pressed button or shown notice");
            }
            finally
            {
                harmony.UnpatchAll(id);
                Faults.Reset();
            }
        }

        private static class BoundProbe
        {
            internal static readonly AccessTools.FieldRef<ThrowingState, int> There = AccessTools.FieldRefAccess<ThrowingState, int>("there");
        }

        private static class UnboundProbe
        {
            internal static readonly AccessTools.FieldRef<ThrowingState, int> Gone = AccessTools.FieldRefAccess<ThrowingState, int>("renamedInAnUpdate");

            [HarmonyPatch(typeof(PatchProbe), nameof(PatchProbe.Target))]
            internal static class Inner
            {
                private static void Postfix(ref int __result) => __result = 3;
            }
        }

        private sealed class ThrowingState
        {
#pragma warning disable CS0169, CS0414
            private int there = 1;
#pragma warning restore CS0169, CS0414
        }

        private class ThrowingSim
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal void SimulateInjector(float delta) => throw new InvalidOperationException("a step that breaks");
        }

        private sealed class DerivedThrowingSim : ThrowingSim
        {
        }

        private static class ThrowingStep
        {
            internal static int Ran;

            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static void Tick(float delta)
            {
                Ran++;
                throw new InvalidOperationException("a step that breaks");
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static object GetSaveStateData()
            {
                Ran++;
                throw new InvalidOperationException("a save hook that breaks");
            }
        }
    }
}
