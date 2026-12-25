#if !PUBLIC_RELEASE
using UnityEngine;

namespace RealisticStackEffects
{
    /// <summary>
    /// Development only (#189): what the unmixed exhaust does aloft, logged
    /// every 2 s while it is on: the gate and its inputs, and over the
    /// particles carried the mix, formed steam share and tint before and
    /// after unmixing.
    /// </summary>
    internal static class UnmixProbe
    {
        private static float gate, soot, exhaust, next;
        private static int count, mixed, whitened, steamy, steamyWithSteam;
        private static float steamyOwn, mixLow = 1f;
        private static float mixAbs, steamSum, ownSum, tintIn, tintOut, tintLow = 1f;

        // A plume's worker notes while another plume, on the main thread, reads the window or is followed in its place.
        private static readonly object Window = new object();

        internal static void Gate(float value, float sootIn, float exhaustIn)
        {
            lock (Window)
                GateHeld(value, sootIn, exhaustIn);
        }

        private static void GateHeld(float value, float sootIn, float exhaustIn)
        {
            // Several plumes: the strongest gate of the window.
            if (value >= gate)
            {
                gate = value;
                soot = sootIn;
                exhaust = exhaustIn;
            }
            if (Time.time < next)
                return;
            next = Time.time + 2f;
            if (count > 0 && (gate > 0f || mixed > 0))
                Debug.Log($"[RealisticStackEffects] Unmix probe: gate {gate:0.00} (soot {soot:0.00}, exhaust {exhaust:0.0} bar); "
                          + $"{count} particles, {mixed} mixed (mean |mix| {mixAbs / count:0.00}), formed steam share mean {steamSum / count:0.000}; "
                          + $"tint mean {tintIn / count:0.00} -> {tintOut / count:0.00}, lowest {tintLow:0.00}, {whitened} under half; "
                          + $"lowest mix {mixLow:0.00}, {steamy} steamy (mix under -0.2), {steamyWithSteam} of them with steam, their steam share mean {(steamy > 0 ? steamyOwn / steamy : 0f):0.000}");
            count = mixed = whitened = steamy = steamyWithSteam = 0;
            steamyOwn = 0f;
            mixLow = 1f;
            mixAbs = steamSum = ownSum = tintIn = tintOut = gate = 0f;
            tintLow = 1f;
        }

        private static ChimneyPlume followed;
        private static float followedUntil;

        // The plume whose particles are noted: one at a time, since each is
        // carried on its own worker. The last to unmix, or the first there is.
        internal static bool Follows(ChimneyPlume plume, float itsGate)
        {
            if (followed != plume && (itsGate > 0f || followed == null || Time.unscaledTime > followedUntil))
                followed = plume;
            if (followed != plume)
                return false;
            followedUntil = Time.unscaledTime + 1f;
            return true;
        }

        internal static void Note(float mix, float steamShare, float before, float after)
        {
            lock (Window)
                NoteHeld(mix, steamShare, before, after);
        }

        private static void NoteHeld(float mix, float steamShare, float before, float after)
        {
            mixLow = Mathf.Min(mixLow, mix);
            if (mix < -0.2f)
            {
                steamy++;
                steamyOwn += steamShare;
                if (steamShare > 1e-4f)
                    steamyWithSteam++;
            }
            count++;
            if (Mathf.Abs(mix) > 0.01f)
                mixed++;
            mixAbs += Mathf.Abs(mix);
            steamSum += steamShare;
            tintIn += before;
            tintOut += after;
            tintLow = Mathf.Min(tintLow, after);
            if (after < 0.5f)
                whitened++;
        }
    }
}
#endif
