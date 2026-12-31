using System.Linq;
using DV;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// What the fireman hears of the mechanical stoker:
    /// <list type="bullet">
    /// <item>The two-cylinder stoker engine and conveyor screw under the cab
    /// deck (<see cref="StokerVoice"/>), chugging at four beats per revolution
    /// and deepening under heavy coal load, stopping dead on a jam.</item>
    /// <item>A subtle distributor-jet steam hiss at the firehole lip that
    /// brightens when the fire door is opened (<see cref="StokerJetHissLevel"/>).</item>
    /// </list>
    /// Driven solely from <see cref="RealisticFirebox.LastStoker"/> and
    /// <see cref="RealisticFirebox.StokerEngineSpeed"/>, so it works identically
    /// on multiplayer hosts and guests without extra network traffic.
    /// </summary>
    internal sealed class StokerSounds : MonoBehaviour
    {
        private const string JetClipName = "SteamRelease_01";
        private const float Reach = 35f;
        private const float FadesWithin = 0.5f;
        private const float DefaultRevsPerSec = 1.5f;
        private const float DefaultWorkingPressure = 2.5f;

        private static AudioClip steady;

        private TrainCar car;
        private AudioSource engineSource;
        private AudioSource jetSource;
        private volatile StokerVoice voice;
        private float shutAt;
        private System.Exception failure;
        private bool failed;

        internal double LastEngineLevel => voice != null ? voice.LastLevel : 0.0;

        public static void Attach(TrainCar car, Transform near)
        {
            if (car == null)
                return;
            var sounds = car.GetComponentInChildren<StokerSounds>(true);
            if (sounds == null)
            {
                var go = new GameObject("[RealisticFiring stoker sounds]");
                go.transform.SetParent(car.transform, false);
                var engine = go.AddComponent<AudioSource>();
                sounds = go.AddComponent<StokerSounds>();
                sounds.car = car;
                sounds.engineSource = engine;
                sounds.Build(car);
            }
            if (sounds.voice == null)
                sounds.voice = new StokerVoice(AudioSettings.outputSampleRate, (uint)(car.ID ?? "").GetHashCode() ^ 0x570CE4u);
            if (near != null)
            {
                var local = car.transform.InverseTransformPoint(near.position);
                // Under the cab deck behind the firehole, where a Standard HT engine sits.
                sounds.transform.localPosition = new Vector3(local.x * 0.5f, Mathf.Max(0.4f, local.y - 1.1f), local.z - 0.35f);
            }
            sounds.RefreshMixer(car);
        }

        private void Build(TrainCar on)
        {
            if (steady == null)
            {
                var rate = AudioSettings.outputSampleRate;
                steady = AudioClip.Create("RF stoker steady", rate, 1, rate, false);
                var ones = new float[rate];
                for (var i = 0; i < ones.Length; i++)
                    ones[i] = 1f;
                steady.SetData(ones, 0);
            }

            engineSource.clip = steady;
            engineSource.loop = true;
            engineSource.playOnAwake = false;
            engineSource.spatialBlend = 1f;
            engineSource.rolloffMode = AudioRolloffMode.Linear;
            engineSource.minDistance = 1.8f;
            engineSource.maxDistance = Reach;
            engineSource.dopplerLevel = 0f;
            engineSource.volume = 1f;

            var jetClip = GameClips.Named(JetClipName);
            if (jetClip != null)
            {
                var jetGo = new GameObject("stoker jet hiss");
                jetGo.transform.SetParent(transform, false);
                // Up near the distributor plate at the base of the firehole.
                jetGo.transform.localPosition = new Vector3(0f, 0.85f, 0.35f);
                jetSource = jetGo.AddComponent<AudioSource>();
                jetSource.clip = jetClip;
                jetSource.loop = true;
                jetSource.playOnAwake = false;
                jetSource.spatialBlend = 1f;
                jetSource.rolloffMode = AudioRolloffMode.Linear;
                jetSource.minDistance = 1.5f;
                jetSource.maxDistance = 22f;
                jetSource.dopplerLevel = 0f;
                jetSource.volume = 0f;
            }
            RefreshMixer(on);
        }

        private void RefreshMixer(TrainCar on)
        {
            var mixer = on != null && on.interior != null
                ? on.interior.GetComponentsInChildren<AudioSource>(true).Select(s => s.outputAudioMixerGroup).FirstOrDefault(g => g != null)
                : null;
            if (mixer == null)
                return;
            if (engineSource != null)
                engineSource.outputAudioMixerGroup = mixer;
            if (jetSource != null)
                jetSource.outputAudioMixerGroup = mixer;
        }

        private void Update()
        {
            if (failure != null)
            {
                Faults.Report("the stoker's sound", car, failure);
                failure = null;
                failed = true;
            }
            if (car == null || !FireboxRegistry.TryGet(car, out var firebox) || !(firebox.LastStoker is StokerFlow flow))
            {
                Silence();
                return;
            }

            var listener = PlayerManager.ActiveCamera != null ? PlayerManager.ActiveCamera.transform : null;
            var near = listener == null || (listener.position - transform.position).sqrMagnitude < Reach * Reach;

            var synth = voice;
            if (synth != null && engineSource != null)
            {
                var spec = firebox.StokerModel?.Spec;
                var rps = spec != null ? spec.RevolutionsPerSecond : DefaultRevsPerSec;
                var workingBar = spec != null ? spec.EngineWorkingPressure : DefaultWorkingPressure;
                var speed = firebox.StokerEngineSpeed;
                var active = !failed && near && (speed > 0.002f || (flow.Jammed && flow.EnginePressure > 0.2f));
                synth.Set(speed, rps, flow.EnginePressure, workingBar, flow.Jammed);
                synth.InCab = PlayerManager.Car == car ? 1f : 0f;
                synth.Open = active ? 1f : 0f;

                if (active)
                {
                    shutAt = Time.time;
                    if (!engineSource.isPlaying && engineSource.isActiveAndEnabled)
                        engineSource.Play();
                }
                else if (engineSource.isPlaying && Time.time - shutAt > FadesWithin)
                {
                    engineSource.Stop();
                }
            }

            if (jetSource != null)
            {
                var jetSum = flow.LeftBackPressure + flow.RightBackPressure
                             + flow.LeftFrontPressure + flow.RightFrontPressure + flow.FinesPressure;
                var settings = Main.Settings;
                var scale = settings == null ? 1f : Mathf.Max(0f, settings.SteamVentVolume) * Mathf.Max(0f, settings.StokerJetVolume);
                var volume = near ? StokerJetHissLevel.Volume(jetSum, firebox.DoorOpening) * scale : 0f;
                jetSource.volume = volume;
                jetSource.pitch = StokerJetHissLevel.Pitch(jetSum);
                if (volume > 0.004f && !jetSource.isPlaying && jetSource.isActiveAndEnabled)
                    jetSource.Play();
                else if (volume <= 0.004f && jetSource.isPlaying)
                    jetSource.Stop();
            }
        }

        private void Silence()
        {
            if (voice != null)
                voice.Open = 0f;
            if (engineSource != null && engineSource.isPlaying && Time.time - shutAt > FadesWithin)
                engineSource.Stop();
            if (jetSource != null && jetSource.isPlaying)
                jetSource.Stop();
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var synth = voice;
            if (synth == null)
                return;
            try
            {
                synth.Fill(data, channels);
            }
            catch (System.Exception e)
            {
                failure = e;
                System.Array.Clear(data, 0, data.Length);
            }
        }
    }
}
