#if !PUBLIC_RELEASE
namespace RealisticFiring.Diagnostics
{
    /// <summary>
    /// Development builds (#233): which step of the controller's frame was slow. A live probe on a player's game
    /// (2026-12-09) caught one 98 ms frame in FireController.Update; this names the step of any frame's update that
    /// takes over <see cref="SlowMs"/>, at most once a second. Not in a public build at all, nor its calls.
    /// </summary>
    internal static class SlowStep
    {
        internal const double SlowMs = 15.0;

#if !PUBLIC_RELEASE
        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        private static double last, toldAt = double.NegativeInfinity;
#endif

        internal static void Begin()
        {
#if !PUBLIC_RELEASE
            last = Clock.Elapsed.TotalMilliseconds;
#endif
        }

        internal static void Mark(string step)
        {
#if !PUBLIC_RELEASE
            var now = Clock.Elapsed.TotalMilliseconds;
            var took = now - last;
            last = now;
            if (took > SlowMs && now - toldAt > 1000.0)
            {
                toldAt = now;
                Main.Mod.Logger.Log($"slow frame step: {step} took {took:F1} ms");
            }
#endif
        }
    }
}
#endif
