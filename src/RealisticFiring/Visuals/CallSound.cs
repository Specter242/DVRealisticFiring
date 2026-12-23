using System.Linq;
using DV;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The tone that goes with another player's call (<see cref="EngineerCalls"/>):
    /// the game's comms radio's own, as it confirms a choice, heard at the
    /// player. Silent where the game has no radio to take it from.
    /// </summary>
    internal static class CallSound
    {
        private const float Volume = 0.6f;
        private const float Reach = 10f;
        private const float LookAgain = 10f;

        private static AudioClip tone;
        private static float lookedAt = float.NegativeInfinity;

        public static void Play()
        {
            var camera = PlayerManager.ActiveCamera;
            if (camera == null || !Find())
                return;
            tone.Play(camera.transform.position, Volume, 1f, 0f, 1f, Reach, default, null, camera.transform);
        }

        // The radio's prefab carries the clip, whether or not the player has one out.
        private static bool Find()
        {
            if (tone != null)
                return true;
            if (Time.unscaledTime - lookedAt < LookAgain)
                return false;
            lookedAt = Time.unscaledTime;
            var radio = Resources.FindObjectsOfTypeAll<RerailController>().FirstOrDefault(r => r.confirmSound != null);
            tone = radio != null ? radio.confirmSound : null;
            return tone != null;
        }
    }
}
