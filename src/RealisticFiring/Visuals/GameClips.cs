using System.Collections.Generic;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The game's own sounds by name. Each cab's and hose's fitting looked
    /// through every loaded clip for its own (tracker #436); here one look
    /// finds all the mod plays, and there is another only when one asked for
    /// was not loaded then, or has been unloaded since.
    /// </summary>
    internal static class GameClips
    {
        private static readonly HashSet<string> Wanted = new HashSet<string>
        {
            "WaterDump_01", "SteamRelease_01", "Steam_AirFlow_01", "Steam_Blowback_01", "Steam_CylinderCock_02", "Whistle_07_Breathy",
            "LeverLimit_08_MetalLight", "LeverLimit_04_MetalMedium", "LeverNotch_04_Tick", "GearGrind_02", "FireDraft_01",
        };

        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private static int scannedIn = -1;

        /// <summary>The loaded clip of this name, or null.</summary>
        internal static AudioClip Named(string name)
        {
            if (Clips.TryGetValue(name, out var clip) && clip != null)
                return clip;
            if (Wanted.Add(name) || scannedIn != Time.frameCount)
                Scan();
            return Clips.TryGetValue(name, out clip) && clip != null ? clip : null;
        }

        private static void Scan()
        {
            scannedIn = Time.frameCount;
            Clips.Clear();
            foreach (var clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                var name = clip.name;
                if (Wanted.Contains(name) && !Clips.ContainsKey(name))
                    Clips[name] = clip;
            }
        }
    }
}
