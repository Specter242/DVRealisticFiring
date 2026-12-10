using System;
using System.Collections.Generic;
using System.Linq;
using DV.ModularAudioCar;
using DV.Simulation.Ports;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealisticFiring.Visuals
{
 internal static class S282SecondAirPumpSound
    {
        internal const string CloneName = "[RealisticFiring second air pump sound]";

        /// <summary>The copy's pitch to the stock pump's: 4 % lower.</summary>
        internal const float PitchFactor = 0.96f;

        // The second pump's middle in the car's frame (S282SecondAirPump's model), where the stock
        // sound is found too near the car's middle to mirror.
        private static readonly Vector3 PumpMiddle = new Vector3(-0.55f, 1.5f, 10.15f);
        private const float MirrorAtLeast = 0.2f;

        private static readonly Dictionary<TrainCar, SecondPumpSound> Clones = new Dictionary<TrainCar, SecondPumpSound>();
        private static readonly Dictionary<TrainCar, bool> Told = new Dictionary<TrainCar, bool>();
        private static readonly HashSet<TrainCar> Failed = new HashSet<TrainCar>();

        /// <summary>
        /// Adds or takes off <paramref name="car"/>'s second pump's sound as its fitting says.
        /// Returns a line for the log the first time each way for each car, or null.
        /// </summary>
        internal static string Ensure(TrainCar car, bool fitted)
        {
            if (car == null)
                return null;
            var wanted = fitted;
            Clones.TryGetValue(car, out var clone);
            if (!wanted)
            {
                if (clone != null)
                    Object.Destroy(clone.gameObject);
                Clones.Remove(car);
                return Tell(car, false, "the second air pump's sound off (not fitted)");
            }
            if (clone != null)
                return null;
            var line = Build(car, out clone);
            if (clone == null)
            {
                Clones.Remove(car);
                return line != null && Failed.Add(car) ? line : null;
            }
            Clones[car] = clone;
            return Tell(car, true, line);
        }

        // Each car's sound is told as it comes on and as it goes off, not again as its audio is built
        // again, nor off for a car whose sound was never on.
        private static string Tell(TrainCar car, bool on, string line)
        {
            Told.TryGetValue(car, out var was);
            if (was == on)
                return null;
            Told[car] = on;
            return line;
        }

        /// <summary>Drops the cars gone since, so their entries do not keep them.</summary>
        internal static void Sweep()
        {
            foreach (var gone in Clones.Keys.Concat(Told.Keys).Concat(Failed).Where(c => c == null).Distinct().ToList())
            {
                Clones.Remove(gone);
                Told.Remove(gone);
                Failed.Remove(gone);
            }
        }

        // The game's pump sound on the car: the layered audio whose reader follows its compressor (not
        // the compressor's switch), not a copy of ours.
        private static LayeredAudio FindSource(TrainCar car, out LayeredAudioPortReader[] readers)
        {
            readers = null;
            var all = car.GetComponentsInChildren<LayeredAudioPortReader>(true).AsEnumerable();
            if (car.interior != null)
                all = all.Concat(car.interior.GetComponentsInChildren<LayeredAudioPortReader>(true));
            var reader = all.FirstOrDefault(r => r != null && r.portId != null
                                                 && r.portId.IndexOf("compressor", StringComparison.OrdinalIgnoreCase) >= 0
                                                 && r.portId.IndexOf("Control", StringComparison.OrdinalIgnoreCase) < 0
                                                 && r.GetComponent<LayeredAudio>() != null
                                                 && r.GetComponentInParent<SecondPumpSound>() == null);
            if (reader == null)
                return null;
            readers = reader.GetComponents<LayeredAudioPortReader>();
            return reader.GetComponent<LayeredAudio>();
        }

        private static string Build(TrainCar car, out SecondPumpSound clone)
        {
            clone = null;
            var flow = car.SimController != null ? car.SimController.simFlow : null;
            if (flow == null)
                return null;
            var source = FindSource(car, out var sourceReaders);
            // Not yet built, or put away: looked for again next second.
            if (source == null || !source.gameObject.activeInHierarchy)
                return null;
            var parent = source.transform.parent;
            // Copied asleep, under a switched-off holder: the stock sound's Doppler has made itself an
            // entity component (DVConvertToEntity) as it woke, which a copy would carry, already
            // converted for the stock source; the copy's Doppler then never makes its own, and its
            // first Enable, from inside the compressor's tick, threw (#218, SpecterMobile jobs
            // 4559 to 4561). Without the carried one, the copy's Doppler wakes as a fresh one does.
            var asleep = new GameObject("[RealisticFiring asleep]");
            asleep.SetActive(false);
            GameObject copy;
            try
            {
                copy = Object.Instantiate(source.gameObject, asleep.transform, false);
                foreach (var carried in copy.GetComponentsInChildren<Component>(true)
                             .Where(c => c != null && c.GetType().Name == "DVConvertToEntity").ToArray())
                    Object.DestroyImmediate(carried);
                copy.transform.SetParent(parent, false);
            }
            finally
            {
                Object.DestroyImmediate(asleep);
            }
            copy.name = CloneName;
            var layered = copy.GetComponent<LayeredAudio>();
            // A layer whose source lies outside the copy would play the stock pump's own source.
            if (layered == null || layered.layers == null || layered.layers.Length != source.layers.Length
                || layered.layers.Any(l => l == null || l.source == null || !l.source.transform.IsChildOf(copy.transform)))
            {
                Object.DestroyImmediate(copy);
                return "the second air pump has no sound: the game's pump sound has a layer outside it to copy";
            }

            var frame = car.transform;
            var stock = frame.InverseTransformPoint(source.transform.position);
            var at = Mathf.Abs(stock.x) >= MirrorAtLeast ? new Vector3(-Mathf.Abs(stock.x), stock.y, stock.z) : PumpMiddle;
            copy.transform.position = frame.TransformPoint(at);

            // Its pitch the stock pump's, a little lower: the base each layer's pitch is worked from, set
            // before its readers start it (the first reset takes it from the copied source, which plays
            // at the stock pump's pitch of the moment, and later resets keep it), and the pitch it plays
            // at now, for a layer no reader pitches.
            layered.Reset();
            for (var i = 0; i < layered.layers.Length; i++)
            {
                var mine = layered.layers[i];
                var theirs = source.layers[i];
                var basePitch = theirs.startPitch > 0f ? theirs.startPitch : theirs.source.pitch;
                mine.startPitch = basePitch * PitchFactor;
                mine.source.pitch = theirs.source.pitch * PitchFactor;
            }
            var readers = copy.GetComponentsInChildren<ALayeredAudioSimReader>(true);
            clone = copy.AddComponent<SecondPumpSound>();
            clone.Readers = readers;
            foreach (var reader in readers)
                reader.Init(car, flow);

            var kinds = string.Join(", ", sourceReaders.Select(r => $"{r.portId} {r.updateType}"));
            return $"the second air pump's sound on, a copy of '{source.name}' ({kinds}; {layered.layers.Length} layers) " +
                   $"at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m in the car frame (the stock at ({stock.x:F2}, {stock.y:F2}, {stock.z:F2})), " +
                   $"{(1f - PitchFactor) * 100f:F0} % lower";
        }
    }

    /// <summary>
    /// The second air pump's copied sound: stops its readers as it goes, and goes as its car's
    /// audio is put away (switched off and back to the game's pool), so a copy never stays
    /// subscribed to a car's ports, nor plays for the next car the audio is given to.
    /// </summary>
    internal sealed class SecondPumpSound : MonoBehaviour
    {
        internal ALayeredAudioSimReader[] Readers;
        private bool stopped;

        private void Stop()
        {
            if (stopped || Readers == null)
                return;
            stopped = true;
            foreach (var reader in Readers)
            {
                if (reader != null)
                    reader.Deinit();
            }
        }

        private void OnDisable()
        {
            Stop();
            Destroy(gameObject);
        }

        private void OnDestroy() => Stop();
    }
}
