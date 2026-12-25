using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// What code run beside the main thread can reach of Unity's native side,
    /// which answers only the main thread: found by following its calls, since
    /// a call on the wrong thread fails only in the game.
    /// </summary>
    internal static class WorkerCode
    {
        // Unity's own mathematics keeps no state and answers any thread.
        private static readonly HashSet<string> AnyThread = new HashSet<string>
        {
            "UnityEngine.Mathf", "UnityEngine.Matrix4x4", "UnityEngine.Quaternion", "UnityEngine.Vector3",
        };

        /// <summary>The native Unity methods <paramref name="start"/> can call, each with the mod's method that leads to it.</summary>
        internal static List<string> NativeCalls(MethodBase start)
        {
            var found = new List<string>();
            var seen = new HashSet<MethodBase> { start };
            var next = new Queue<(MethodBase Method, string From)>();
            next.Enqueue((start, start.Name));
            while (next.Count > 0)
            {
                var (method, from) = next.Dequeue();
                foreach (var called in HarmonyLib.PatchProcessor.GetOriginalInstructions(method).Select(i => i.operand).OfType<MethodBase>())
                {
                    var type = called.DeclaringType;
                    var assembly = type?.Assembly.GetName().Name ?? "";
                    var unity = assembly.StartsWith("UnityEngine");
                    if (!unity && !assembly.StartsWith("Realistic") || called.ContainsGenericParameters || !seen.Add(called))
                        continue;
                    var by = unity ? from : $"{type.Name}.{called.Name}";
                    if (called.GetMethodBody() != null)
                        next.Enqueue((called, by));
                    else if (unity && !AnyThread.Contains(type.FullName))
                        found.Add($"{type.FullName}.{called.Name} from {from}");
                }
            }
            return found;
        }

        /// <summary>
        /// The mod's statics <paramref name="start"/> can write, or look up in or add to: another worker, or the main
        /// thread, may be at them at the same time.
        /// </summary>
        internal static List<string> SharedStatics(MethodBase start)
        {
            var found = new HashSet<string>();
            foreach (var method in Walk(start))
                foreach (var code in HarmonyLib.PatchProcessor.GetOriginalInstructions(method))
                    if (code.operand is FieldInfo field && field.IsStatic && (field.DeclaringType?.Assembly.GetName().Name ?? "").StartsWith("Realistic")
                        && (code.opcode == System.Reflection.Emit.OpCodes.Stsfld
                            || typeof(System.Collections.ICollection).IsAssignableFrom(field.FieldType) && !field.FieldType.IsArray))
                        found.Add($"{field.DeclaringType.Name}.{field.Name} in {method.DeclaringType?.Name}.{method.Name}");
            return found.ToList();
        }

        /// <summary>How many of the mod's own methods <paramref name="start"/> reaches, so a walk that found nothing is known to have walked.</summary>
        internal static int Reached(MethodBase start) => Walk(start).Count;

        private static HashSet<MethodBase> Walk(MethodBase start)
        {
            var seen = new HashSet<MethodBase> { start };
            var next = new Queue<MethodBase>(seen);
            while (next.Count > 0)
                foreach (var called in HarmonyLib.PatchProcessor.GetOriginalInstructions(next.Dequeue()).Select(i => i.operand).OfType<MethodBase>())
                    if ((called.DeclaringType?.Assembly.GetName().Name ?? "").StartsWith("Realistic")
                        && !called.ContainsGenericParameters && called.GetMethodBody() != null && seen.Add(called))
                        next.Enqueue(called);
            return seen;
        }
    }
}
