using System;
using RealisticFiring.Visuals;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The S282 injector's materials in every paint (tracker #170): the default name and its instance first, then the
    /// same part of another paint, never another part or another engine's.
    /// </summary>
    internal static class S282PaintChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            check(S282InjectorCab.Named("LocoS282A_Body", "LocoS282A_Body") && S282InjectorCab.Named("LocoS282A_Body (Instance)", "LocoS282A_Body"),
                "the default paint's material is taken by its name or its instance");
            foreach (var paint in new[] { "DVRTNew", "MuseumNew", "MuseumAbandoned", "Primer", "Exploded" })
                check(S282InjectorCab.Painted($"LocoS282A{paint}_Interior", "LocoS282A_Interior")
                      && S282InjectorCab.Painted($"LocoS282A{paint}_Body (Instance)", "LocoS282A_Body"),
                    $"the {paint} paint's body and interior stand in for the default ones");
            check(!S282InjectorCab.Painted("LocoS282B_Body", "LocoS282A_Body") && !S282InjectorCab.Painted("LocoS282A_Interior", "LocoS282A_Body")
                  && !S282InjectorCab.Painted("LocoS282ADVRTNew_Gauges", "LocoS282A_Interior") && !S282InjectorCab.Painted("LocoS282A_Interior_Labels", "LocoS282A_Interior"),
                "no other part, label or engine is taken for a paint");
        }
    }
}
