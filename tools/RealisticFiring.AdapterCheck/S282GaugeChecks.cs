using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealisticFiring.Visuals;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
    internal static class S282GaugeChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            // Transform needs Unity. Check the live fitting path here, alongside the Core
            // tests for CabShift on stock, shortened and lengthened S282 arrangements.
            var fit = AccessTools.Method(typeof(S282TwoPersonCab), "Fit");
            var calls = PatchProcessor.GetOriginalInstructions(fit).Select(i => i.operand).OfType<MethodInfo>().ToList();
            check(calls.Contains(AccessTools.Method(typeof(CabFrame), nameof(CabFrame.Of)))
                  && !calls.Contains(AccessTools.PropertyGetter(typeof(Component), nameof(Component.transform))),
                "S282 two-person gauges use the movable cab frame instead of TrainCar.transform");
            check(calls.Count(m => m.DeclaringType == typeof(Transform) && m.Name == nameof(Transform.InverseTransformPoint)) == 2
                  && calls.Contains(AccessTools.Method(typeof(S282GaugePlumbing), nameof(S282GaugePlumbing.Fit))),
                "S282 gauge plumbing receives both stock and moved pivots in the interior");
        }
    }
}
