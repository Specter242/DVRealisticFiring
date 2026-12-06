using System;
using System.Runtime.Serialization;
using LocoSim.Implementations;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// An engine that stands in for another (tracker #173): Rearranged S060's engine slot ticks the arrangement's
    /// engine, its <c>Selected</c>, in its place, and the readings follow that one.
    /// </summary>
    internal static class EngineWrapperChecks
    {
        private sealed class Slot : ReciprocatingSteamEngine
        {
            private Slot() : base(null) { }

            internal ReciprocatingSteamEngine Inner;
            internal ReciprocatingSteamEngine Selected => Inner;
        }

        private sealed class Plain : ReciprocatingSteamEngine
        {
            private Plain() : base(null) { }
        }

        internal static void Run(Action<bool, string> check)
        {
            var inner = (ReciprocatingSteamEngine)FormatterServices.GetUninitializedObject(typeof(ReciprocatingSteamEngine));
            var slot = (Slot)FormatterServices.GetUninitializedObject(typeof(Slot));
            slot.Inner = inner;
            check(EngineCylinders.Working(slot) == inner, "a slot's readings come from the engine it runs");
            slot.Inner = null;
            check(EngineCylinders.Working(slot) == slot, "a slot running no engine stands for itself");
            check(EngineCylinders.Working(inner) == inner, "the stock engine stands for itself");
            var plain = (Plain)FormatterServices.GetUninitializedObject(typeof(Plain));
            check(EngineCylinders.Working(plain) == plain, "an engine of its own kind, wrapping none, stands for itself");
            check(EngineCylinders.Working(null) == null, "no engine, none");
        }
    }
}
