using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using DV.HUD;
using HarmonyLib;
using RealisticFiring.Multiplayer;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
    internal static class MultiplayerCabChecks
    {
        private static readonly FieldInfo CachedPtr = AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr");

        internal static void Run(Type trainCar, Action<bool, string> check)
        {
            const string owner = "RealisticFiring.AdapterCheck.MultiplayerCab";
            var otherMod = new Harmony(owner + ".OtherMod");
            var load = AccessTools.DeclaredMethod(trainCar, "OnTrainCarInteriorLoaded");
            var waitForInterior = AccessTools.DeclaredMethod(trainCar, "WaitForInterior");
            var hook = AccessTools.DeclaredMethod(trainCar, "HookControls");
            var targets = CabControlsCompatibility.PatchTargets(trainCar);
            var helpers = targets.SelectMany(method => CabControlsCompatibility.Transpile(PatchProcessor.GetOriginalInstructions(method)))
                .Select(instruction => instruction.operand as MethodInfo)
                .Where(method => method?.DeclaringType == typeof(CabControlsCompatibility)).ToArray();
            check(targets.Length == 4 && helpers.Count(method => method.Name == "Discover") == 1
                && helpers.Count(method => method.Name == "ResolvePort") == 2 && helpers.Count(method => method.Name == "Kind") == 2,
                "installed Multiplayer cab hookup uses feeder discovery, both port reads, and null-safe scroll logging");

            var warnings = new List<string>();
            try
            {
                CabControlsCompatibility.Install(owner, _ => { }, warnings.Add);
                check(warnings.Count == 0 && targets.Concat(new MethodBase[] { load, waitForInterior, hook }).All(method =>
                    Harmony.GetPatchInfo(method)?.Owners.Contains(owner) == true),
                    "all seven Multiplayer cab patch targets install against the installed assembly"
                    + (warnings.Count > 0 ? ": " + string.Join("; ", warnings) : ""));

                var car = LiveObject(trainCar);
                var otherCar = LiveObject(trainCar);
                var interior = LiveObject(typeof(GameObject));
                var manager = (InteriorControlsManager)LiveObject(typeof(InteriorControlsManager));
                var otherManager = (InteriorControlsManager)LiveObject(typeof(InteriorControlsManager));
                Notify(car, null);
                check(true, "a null interior notification skips Multiplayer's load coroutine");

                // Another prefix handles notifications here so there is no
                // native StartCoroutine call. RF must still observe them.
                otherMod.Patch(load, prefix: new HarmonyMethod(typeof(MultiplayerCabChecks), nameof(SkipLoad)) { priority = Priority.First + 1 });
                Notify(car, interior);
                Notify(otherCar, interior);
                var pendingSetup = (IEnumerator)waitForInterior.Invoke(car, null);
                var hooking = StartHooks(car, manager);
                var otherHooks = StartHooks(otherCar, otherManager);
                var waiting = Pending(hooking);
                var otherWaiting = Pending(otherHooks);
                check(waiting != null && otherWaiting != null, "real Multiplayer hook coroutines wait for cab controls to initialize");
                Notify(car, null);
                var readyToExit = waiting?.keepWaiting == false;
                Notify(car, interior);
                check(readyToExit && !hooking.MoveNext() && !pendingSetup.MoveNext() && otherWaiting?.keepWaiting == true,
                    "unload cancels real hook and pending setup coroutines for that car, including across a quick reload");

                var reloaded = StartHooks(car, manager);
                var reloadedWaiting = Pending(reloaded);
                check(reloadedWaiting != null, "a reloaded cab can start its own Multiplayer hooks");
                CachedPtr.SetValue(manager, IntPtr.Zero);
                check(reloadedWaiting?.keepWaiting == false && !reloaded.MoveNext(),
                    "destroying the controls manager wakes the wait and exits without a notification");

                // Stand in for a second patch's hook loop to exercise the
                // per-control timeout stage without Unity time or logging.
                otherMod.Patch(hook, prefix: new HarmonyMethod(typeof(MultiplayerCabChecks), nameof(ReplaceHooks)));
                var probe = (HookProbe)LiveObject(typeof(HookProbe));
                var replacement = StartHooks(otherCar, probe);
                var nested = replacement.MoveNext() ? replacement.Current as IEnumerator : null;
                var controlWait = nested != null ? Pending(nested) : null;
                Notify(otherCar, null);
                check(controlWait?.keepWaiting == false && !nested.MoveNext() && !replacement.MoveNext()
                    && probe.Polls == 1 && !probe.Resumed && probe.Disposed,
                    "unload abandons the active control timeout from another patch before its predicate or hookup can run again");

                void Notify(object target, object cab) => load.Invoke(target, new[] { cab });
                IEnumerator StartHooks(object target, InteriorControlsManager controls) => (IEnumerator)hook.Invoke(target, new object[] { controls });
            }
            finally
            {
                otherMod.UnpatchAll(otherMod.Id);
                new Harmony(owner).UnpatchAll(owner);
            }
        }

        private static UnityEngine.Object LiveObject(Type type)
        {
            var instance = (UnityEngine.Object)FormatterServices.GetUninitializedObject(type);
            CachedPtr.SetValue(instance, new IntPtr(1));
            return instance;
        }

        private static CustomYieldInstruction Pending(IEnumerator routine) =>
            routine.MoveNext() && routine.Current is CustomYieldInstruction wait && wait.keepWaiting ? wait : null;

        private static bool SkipLoad() => false;

        private static bool ReplaceHooks(InteriorControlsManager __0, ref IEnumerator __result)
        {
            __result = NestedHooks((HookProbe)__0);
            return false;
        }

        private static IEnumerator NestedHooks(HookProbe probe)
        {
            yield return probe.Run();
        }

        private sealed class HookProbe : InteriorControlsManager
        {
            public int Polls;
            public bool Resumed;
            public bool Disposed;

            public IEnumerator Run()
            {
                try
                {
                    yield return new WaitUntil(() => { Polls++; return false; });
                    Resumed = true;
                }
                finally
                {
                    Disposed = true;
                }
            }
        }
    }
}
