using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Sim;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// Contains a failure in the sim steps and save hooks the mod runs in
    /// (audit 2026-11-09). The game's sim loop and its car loader have no
    /// catch of their own: one exception in a step, the mod's or a patch's on
    /// a stock one, stopped every component after it on that car each frame,
    /// and one in a save hook could abort the save or the loading of the
    /// game's cars. A finalizer on each ends the failed step there, and
    /// <see cref="Faults"/> logs it once and counts the rest.
    /// </summary>
    internal static class TickGuard
    {
        private const string Tick = "Tick";
        private const string Save = "GetSaveStateData";
        private const string Load = "SetSaveStateData";

        // The stock steps the mod's patches run in.
        private static readonly (Type Type, string[] Methods)[] Stock =
        {
            (typeof(Boiler), new[] { Tick, "SimulateInjector", "SimulateBlowdown", "SimulateWaterLevel", "SimulateCrownSheet", Save, Load }),
            (typeof(ReciprocatingSteamEngine), new[] { Tick, "SimulateMeanTorque", "SimulateSteamChest", "SimulateValveFlow", Save, Load }),
            (typeof(ResourceContainer), new[] { Save, Load }),
            (typeof(SteamCompressor), new[] { Tick }),
            (typeof(SteamExhaust), new[] { Tick }),
        };

        // The steps with a guard on them.
        private static readonly HashSet<(Type Type, string Step)> OnStep = new HashSet<(Type Type, string Step)>();

        /// <summary>The steps to guard: the stock ones, and the mod's own sim components'.</summary>
        internal static IEnumerable<(Type Type, string Method)> Guarded(IEnumerable<Type> modTypes)
        {
            foreach (var (type, methods) in Stock)
                foreach (var method in methods)
                    yield return (type, method);
            foreach (var type in modTypes.Where(t => t != null && !t.IsAbstract && typeof(SimComponent).IsAssignableFrom(t)))
                foreach (var method in new[] { Tick, Save, Load })
                    if (AccessTools.DeclaredMethod(type, method) != null)
                        yield return (type, method);
        }

        /// <summary>Puts the guard on each step; returns those it could not be put on.</summary>
        public static List<string> Install(Harmony harmony, IEnumerable<Type> modTypes, Action<string> error) =>
            Install(harmony, Guarded(modTypes).ToList(), error);

        internal static List<string> Install(Harmony harmony, IEnumerable<(Type Type, string Method)> steps, Action<string> error)
        {
            var failed = new List<string>();
            var any = AccessTools.DeclaredMethod(typeof(TickGuard), nameof(Contain));
            foreach (var (type, name) in steps)
            {
                try
                {
                    var method = AccessTools.DeclaredMethod(type, name);
                    if (method == null)
                        throw new MissingMethodException(type.FullName, name);
                    var own = method.IsStatic ? null : AccessTools.DeclaredMethod(typeof(OfStep), name);
                    harmony.Patch(method, finalizer: new HarmonyMethod(own ?? any));
                    OnStep.Add((type, name));
                }
                catch (Exception e)
                {
                    failed.Add($"{type.Name}.{name}");
                    error?.Invoke($"No guard on {type.Name}.{name}; a failure there is not contained: {e.GetBaseException().GetType().Name}: {e.GetBaseException().Message}");
                }
            }
            return failed;
        }

        // The save hooks', and any step's without its own below.
        private static Exception Contain(Exception __exception, MethodBase __originalMethod, object __instance) =>
            __exception == null ? null : Contained(__exception, __instance, __originalMethod.DeclaringType, __originalMethod.Name);

        // The sim steps', by their names. They run some 80 times a frame, nearly always with nothing to contain, so they
        // ask Harmony for no more than they need: the method itself costs a lookup on every call.
        private static class OfStep
        {
            private static Exception Tick(Exception __exception, object __instance) => End(__exception, __instance, nameof(Tick));
            private static Exception SimulateInjector(Exception __exception, object __instance) => End(__exception, __instance, nameof(SimulateInjector));
            private static Exception SimulateBlowdown(Exception __exception, object __instance) => End(__exception, __instance, nameof(SimulateBlowdown));
            private static Exception SimulateWaterLevel(Exception __exception, object __instance) => End(__exception, __instance, nameof(SimulateWaterLevel));
            private static Exception SimulateCrownSheet(Exception __exception, object __instance) => End(__exception, __instance, nameof(SimulateCrownSheet));
            private static Exception SimulateMeanTorque(Exception __exception, object __instance) => End(__exception, __instance, nameof(SimulateMeanTorque));
            private static Exception SimulateSteamChest(Exception __exception, object __instance) => End(__exception, __instance, nameof(SimulateSteamChest));
            private static Exception SimulateValveFlow(Exception __exception, object __instance) => End(__exception, __instance, nameof(SimulateValveFlow));

            private static Exception End(Exception exception, object instance, string step) =>
                exception == null ? null : Contained(exception, instance, DeclaringType(instance.GetType(), step), step);

            // The guard may be on the instance's base, and another mod's class between them have a step of its own.
            private static Type DeclaringType(Type type, string step)
            {
                while (type != null && !OnStep.Contains((type, step)))
                    type = type.BaseType;
                return type;
            }
        }

        // Apart from the finalizers: the lambda's closure is made as this is entered, failed or not.
        private static Exception Contained(Exception exception, object instance, Type type, string step)
        {
            // A fire that cannot be stepped gives no heat, where its last
            // tick's would have stood in the port for good.
            if (step == Tick)
            {
                if (instance is RealisticFirebox coal)
                    coal.NoHeat();
                else if (instance is RealisticOilFirebox oil)
                    oil.NoHeat();
            }
            Faults.ReportFor($"{type?.Name}.{step}", () => CarOf(instance), exception);
            return null;
        }

        // The engine a failing step belongs to: a sim component doesn't know its car. Looked for only when it is logged.
        private static TrainCar CarOf(object instance)
        {
            var spawner = instance is SimComponent ? CarSpawner.Instance : null;
            if (spawner == null || spawner.AllCars == null)
                return null;
            return spawner.AllCars.FirstOrDefault(car => car != null && car.SimController != null
                && car.SimController.SimulationFlow?.OrderedSimComps?.Contains((SimComponent)instance) == true);
        }
    }
}
