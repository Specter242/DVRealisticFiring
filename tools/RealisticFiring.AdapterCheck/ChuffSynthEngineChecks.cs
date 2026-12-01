using System;
using RealisticFiring.Visuals;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The chuff synthesizer on each engine from its own figures (ChuffSynth,
    /// ExhaustSpecs): which engines it is heard on, and the exhaust it builds
    /// for each from the game's engine definition and the mod's profile.
    /// </summary>
    internal static class ChuffSynthEngineChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            check(ChuffSynth.Voices("LocoS282A") && ChuffSynth.Voices("LocoS060"),
                "the chuff synthesizer is heard on the S282 and the S060");
            check(ChuffSynth.Voices("Jk3A") && ChuffSynth.Voices("FEF-3") && ChuffSynth.Voices("S484-840A")
                  && ChuffSynth.Voices("S464-730") && ChuffSynth.Voices("em_lms_8f_loc_grey") && ChuffSynth.Voices("A.T.&S.F. 2901-A"),
                "and on every other engine the mod fires, coal and the oil-fired 2901");
            check(!ChuffSynth.Voices("S484-841A") && !ChuffSynth.Voices("S040F") && !ChuffSynth.Voices("LocoDE2")
                  && !ChuffSynth.Voices("GWI40xx") && !ChuffSynth.Voices(null),
                "but never the GS-4 or C-16 (not the mod's), a diesel, or an engine the mod doesn't fire");

            var s282 = ChuffSynth.Spec("LocoS282A", 2, 0.61f, 0.711f);
            check(s282.Bore == 0.66f && s282.Stroke == 0.762f && s282.Cylinders == 2 && s282.Clearance == 0.09f
                  && Math.Abs(s282.NozzleDiameter - 0.15f) < 1e-4f && Math.Abs(s282.ChimneyDiameter - 0.48f) < 1e-4f
                  && Math.Abs(s282.ChimneyLength - 1.6f) < 1e-4f && s282.Superheated
                  && s282.SteamTemperature > 327f && s282.SteamTemperature < 335f,
                $"the S282's exhaust is the one the owner passed: {ChuffSynth.Describe(s282)}");

            var s060 = ChuffSynth.Spec("LocoS060", 2, 0.42f, 0.61f);
            check(s060.Bore == 0.419f && s060.Stroke == 0.610f && !s060.Superheated
                  && Math.Abs(s060.NozzleDiameter - 0.15f * 0.419f / 0.66f) < 1e-4f
                  && s060.ChimneyDiameter < 0.32f && s060.ChimneyLength < 1.05f,
                $"the S060's is its own, saturated, its nozzle the S282's share of its piston: {ChuffSynth.Describe(s060)}");
        }
    }
}
