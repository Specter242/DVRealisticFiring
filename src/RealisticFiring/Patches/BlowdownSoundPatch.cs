using System.Collections.Generic;
using DV.Simulation.Ports;
using HarmonyLib;
using RealisticFiring.Sim;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// The boiler blowdown louder (#213, #231, <see cref="BlowdownSoundLevel"/>): as the game sets up an engine's sound,
    /// each source its blowdown's flow drives plays a louder copy of its clip, made for the "Blowdown" volume. A change
    /// of that volume remakes the copy and swaps it on the sources already set up. The safety valves and cylinder
    /// cocks, on the same clip, keep the game's. Engines the mod leaves stock keep theirs.
    /// </summary>
    [HarmonyPatch(typeof(LayeredAudioPortReader), nameof(LayeredAudioPortReader.Init))]
    internal static class BlowdownSoundPatch
    {
        internal const string PortSuffix = ".BLOWDOWN_FLOW_NORMALIZED";

        // Each game clip to its copy at the volume made, and each copy back to its game clip.
        private static readonly Dictionary<AudioClip, AudioClip> Louder = new Dictionary<AudioClip, AudioClip>();
        private static readonly Dictionary<AudioClip, AudioClip> Original = new Dictionary<AudioClip, AudioClip>();
        // The blowdown's sources set up, each with its game clip, to swap again when the volume changes.
        private static readonly List<KeyValuePair<AudioSource, AudioClip>> Sources = new List<KeyValuePair<AudioSource, AudioClip>>();
        private static float made = -1f;
        private static bool warned;

        private static float Volume => BlowdownSoundLevel.Step(Main.Settings != null ? Main.Settings.BlowdownVolume : BlowdownSoundLevel.DefaultVolume);

        private static void Postfix(LayeredAudioPortReader __instance, TrainCar car)
        {
            if (__instance == null || __instance.portId == null || !__instance.portId.EndsWith(PortSuffix, System.StringComparison.Ordinal))
                return;
            if (car == null || LeftStock.IsExcluded(car))
                return;
            try
            {
                Refresh();
                foreach (var source in __instance.GetComponentsInChildren<AudioSource>(true))
                {
                    var clip = source.clip;
                    if (clip == null)
                        continue;
                    if (Original.TryGetValue(clip, out var game))
                        clip = game;
                    if (!Sources.Exists(s => s.Key == source))
                        Sources.Add(new KeyValuePair<AudioSource, AudioClip>(source, clip));
                    Swap(source, LouderCopy(clip));
                }
            }
            catch (System.Exception e)
            {
                if (!warned)
                {
                    warned = true;
                    Main.Mod.Logger.Warning($"{car.ID}: the blowdown's sound kept as the game plays it: {e.Message}");
                }
            }
        }

        /// <summary>After a settings change: a changed volume remakes the copies and swaps them on the live sources.</summary>
        internal static void Refresh()
        {
            var volume = Volume;
            if (made >= 0f && Mathf.Approximately(volume, made))
                return;
            var first = made < 0f;
            made = volume;
            if (first)
                return;
            try
            {
                var old = new List<AudioClip>(Original.Keys);
                Louder.Clear();
                Original.Clear();
                Sources.RemoveAll(s => s.Key == null || s.Value == null);
                foreach (var s in Sources)
                    Swap(s.Key, LouderCopy(s.Value));
                // The old copies are no longer played.
                foreach (var clip in old)
                    if (clip != null)
                        Object.Destroy(clip);
            }
            catch (System.Exception e)
            {
                if (!warned)
                {
                    warned = true;
                    Main.Mod.Logger.Warning($"the blowdown's volume not applied: {e.Message}");
                }
            }
        }

        private static void Swap(AudioSource source, AudioClip copy)
        {
            if (source == null || copy == null || source.clip == copy)
                return;
            var playing = source.isPlaying;
            var at = source.timeSamples;
            source.clip = copy;
            if (playing)
            {
                source.Play();
                source.timeSamples = Mathf.Min(at, copy.samples - 1);
            }
        }

        private static AudioClip LouderCopy(AudioClip clip)
        {
            if (Louder.TryGetValue(clip, out var copy))
                return copy;
            copy = null;
            var data = new float[clip.samples * clip.channels];
            if (data.Length > 0 && clip.GetData(data, 0))
            {
                var peak = BlowdownSoundLevel.Apply(data, made);
                copy = AudioClip.Create(clip.name + " (blowdown, louder)", clip.samples, clip.channels, clip.frequency, false);
                copy.SetData(data, 0);
                Original[copy] = clip;
                Main.Mod.Logger.Log($"the blowdown's clip {clip.name} at volume {made:F1}: {BlowdownSoundLevel.GainDb(made):F1} dB (peak {peak:F2})");
            }
            else
                Main.Mod.Logger.Log($"the blowdown's clip {clip.name} could not be read ({clip.loadType}); kept as the game plays it");
            // A clip that can't be read is remembered as such, and not tried again.
            Louder[clip] = copy;
            return copy;
        }
    }
}
