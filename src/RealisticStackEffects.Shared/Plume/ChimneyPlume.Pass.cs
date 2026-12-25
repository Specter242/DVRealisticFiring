using System;
using System.Collections.Generic;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
    internal sealed partial class ChimneyPlume
    {
        // A pass of the plume's particles in three parts. In its turn in the
        // frame's Update the plume emits, and reads its particles and all it
        // needs of the scene; a worker thread then works out the cloud, the
        // sooty core, the engine's other steam and what the light volume is
        // made from, while the game goes on; and once every script has had
        // its Update, still before the engine moves its particles, what the
        // worker left goes up (PlumePassEnd). So the frame shows what it did
        // when all of it ran on the main thread, where at seven engines it
        // took a millisecond.

        /// <summary>One system's particles through a pass: the cloud's or the sooty core's.</summary>
        private sealed class CloudPass
        {
            public readonly List<Vector4> Shape;
            public readonly List<Vector4> Extra;
            public ParticleSystem.Particle[] Buffer = new ParticleSystem.Particle[0];
            public ParticleSystem System;
            public PlumeAloft Plume;
            // Whether it holds a pass to work out.
            public bool Taken;
            public int Count;
            public PlumeAloft.Air Air;
            public Vector3 Emitter;
            public Vector3 Axis;
            public float Zone;
            public Vector3 ZoneTop;
            public Vector3 Carried;
            public float Step;
            public float Time;
            public bool Compact;
            public bool Tiled;
            public bool Wisps;
            public bool Bounded;
            // Where its particles are, and the widest of them: the tiled renderer's bounds.
            public Vector3 Low;
            public Vector3 High;
            public float Widest;
            public PlumeVolume.Way ToVolume;
            // A particle takes 2 to 3 us, and another thread some 10 to begin.
            public const int FewestInPart = 48;
            public static readonly int MostParts = Mathf.Clamp(Environment.ProcessorCount - 2, 1, 4);
            // Those due their turn to be worked out in full, for as many threads as share them.
            public Turn[] Due = new Turn[0];
            private readonly List<PartWork> others = new List<PartWork>();

            public struct Turn
            {
                public int Place;
                public bool InZone;
                public Vector3 DrawnAt;
                public float Age;
            }

            public CloudPass(List<Vector4> shape, List<Vector4> extra)
            {
                Shape = shape;
                Extra = extra;
            }

            // Has its first <paramref name="due"/> turns worked out in this many parts, the first of them here.
            public void Divide(ChimneyPlume plume, int due, int parts)
            {
                while (others.Count < parts - 1)
                    others.Add(new PartWork(plume, this));
                for (var k = 1; k < parts; k++)
                    others[k - 1].Start(due * k / parts, due * (k + 1) / parts);
                Exception failure = null;
                var tally = default(PlumeAloft.Tally);
                try
                {
                    plume.CarryDue(this, 0, due / parts, ref tally);
                }
                catch (Exception e)
                {
                    failure = e;
                }
                // First whatever no thread has come to, then wait for the rest.
                for (var k = 1; k < parts; k++)
                    others[k - 1].RunIfWaiting();
                Plume.Add(in tally);
                for (var k = 1; k < parts; k++)
                {
                    failure = others[k - 1].Join() ?? failure;
                    Plume.Add(in others[k - 1].Tally);
                }
                if (failure != null)
                    throw new InvalidOperationException("a part of the plume's particles", failure);
            }
        }

        /// <summary>A part of a cloud's particles, on a thread of its own.</summary>
        private sealed class PartWork : BackgroundWork
        {
            private readonly ChimneyPlume plume;
            private readonly CloudPass pass;
            private int from;
            private int to;
            public PlumeAloft.Tally Tally;

            public PartWork(ChimneyPlume plume, CloudPass pass)
            {
                this.plume = plume;
                this.pass = pass;
            }

            public void Start(int first, int past)
            {
                from = first;
                to = past;
                Tally = default;
                Start();
            }

            protected override void Run() => plume.CarryDue(pass, from, to, ref Tally);
        }

        /// <summary>The engine's other steam, beside its cloud where it isn't sorted against it.</summary>
        private sealed class VentWork : BackgroundWork
        {
            private readonly ChimneyPlume plume;
            public VentWork(ChimneyPlume plume) => this.plume = plume;
            protected override void Run() => plume.vents.Work();
        }

        private sealed class PassWork : BackgroundWork
        {
            private readonly ChimneyPlume plume;
            public PassWork(ChimneyPlume plume) => this.plume = plume;
            protected override void Run() => plume.WorkPass();
        }

        // The plumes whose pass is being worked out, in the order they began.
        private static readonly List<ChimneyPlume> Passing = new List<ChimneyPlume>();

        private CloudPass smokePass;
        private CloudPass sootPass;
        private PassWork passWork;
        private bool passing;
        private bool passFailed;
        // Whether the engine's other steam and the light volume have a part in the pass.
        private bool passVents;
        private bool passLight;
        private VentWork ventWork;
        private PlumeVolume.Way ventsToVolume;
#if !PUBLIC_RELEASE
        private PlumeInputs passInputs;
        // The worker's own time on the particles and on their shader values.
        private long carryTicks;
        private long customTicks;
#endif

        private CloudPass PassOf(ParticleSystem system) =>
            system == sootCore
                ? sootPass ?? (sootPass = new CloudPass(sootShapeData, sootExtraData))
                : smokePass ?? (smokePass = new CloudPass(shapeData, extraData));

        // On the worker: nothing here may ask Unity's main-thread parts anything.
        private void WorkPass()
        {
            // Begun first, for it to be done beside the cloud.
            var apart = passVents && vents.Alone && smokePass != null && smokePass.Taken && smokePass.Count >= CloudPass.FewestInPart;
            if (apart)
                ventWork.Start();
            Exception failure = null;
            try
            {
                WorkCloud(smokePass);
                WorkCloud(sootPass);
            }
            finally
            {
                if (apart)
                    failure = ventWork.Join();
            }
            if (failure != null)
                throw new InvalidOperationException("the engine's other steam", failure);
            if (!passVents)
                return;
            if (!apart)
                vents.Work();
            if (passLight)
                volume?.Gather(ventsToVolume, vents.Buffer, vents.Count);
        }

        private void WorkCloud(CloudPass pass)
        {
            if (pass == null || !pass.Taken)
                return;
#if PUBLIC_RELEASE
            Carry(pass);
            Describe(pass);
#else
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            Carry(pass);
            var carried = System.Diagnostics.Stopwatch.GetTimestamp();
            Describe(pass);
            carryTicks += carried - started;
            customTicks += System.Diagnostics.Stopwatch.GetTimestamp() - carried;
#endif
            if (passLight)
                volume?.Gather(pass.ToVolume, pass.Buffer, pass.Count);
        }

        private void StartPass()
        {
            passing = true;
            Passing.Add(this);
            if (passVents && ventWork == null)
                ventWork = new VentWork(this);
            (passWork ?? (passWork = new PassWork(this))).Start();
            if (!PlumePassEnd.Runs)
                FinishPasses();
        }

        /// <summary>Puts up what the workers have made of this frame's passes; those not yet begun are worked out here.</summary>
        internal static void FinishPasses()
        {
            if (Passing.Count == 0)
                return;
            // First whatever no worker has come to, then wait for the rest.
            foreach (var plume in Passing)
                plume.passWork.RunIfWaiting();
            try
            {
                foreach (var plume in Passing)
                {
                    try
                    {
                        plume.FinishPass();
                    }
                    catch (Exception e)
                    {
                        // One plume's failure is not the others'.
                        plume.PassFailed(e);
                    }
                }
            }
            finally
            {
                Passing.Clear();
            }
        }

        private void PassFailed(Exception failure)
        {
            if (passFailed)
                return;
            passFailed = true;
            StackHost.Mod?.Logger.LogException($"The plume of {SafeCarName()} failed", failure);
        }

        private void FinishPass()
        {
            if (!passing)
                return;
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            passing = false;
            var failure = passWork.Join();
            try
            {
                if (failure == null)
                    ShowPass();
            }
            catch (Exception e)
            {
                failure = e;
            }
            if (failure != null)
                PassFailed(failure);
            StackHost.PlumeTimed?.Invoke(start);
#if !PUBLIC_RELEASE
            if (StackHost.PhaseTimed != null && StackHost.Settings != null && StackHost.Settings.StatusLogInterval > 0)
            {
                var now = System.Diagnostics.Stopwatch.GetTimestamp();
                StackHost.PhaseTimed(PlumePhase.Carry, now - carryTicks);
                StackHost.PhaseTimed(PlumePhase.CustomData, now - customTicks);
            }
            carryTicks = customTicks = 0L;
            DevTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
            LogStatus(passInputs);
#endif
        }

        // Lets a pass go: the plume, or part of what it works on, is being taken away.
        private void DropPass()
        {
            if (!passing)
                return;
            passing = false;
            passWork.Join();
            Passing.Remove(this);
        }

        private void ShowPass()
        {
            var top = 0f;
            ShowCloud(smokePass, ref top);
            ShowCloud(sootPass, ref top);
            plumeTop = top;
            if (passVents)
            {
                using (StackHost.TimePhase(PlumePhase.Vents))
                    vents.Show();
            }
            if (!passLight || volume == null)
                return;
            var sun = Sun();
            using (StackHost.TimePhase(PlumePhase.VolumeSubmit))
                volume.End(sun != null && sun.isActiveAndEnabled ? -sun.transform.forward : Vector3.zero,
                    Look.Volume, Look.VolumeDensity, volumeMaterials);
        }

        private void ShowCloud(CloudPass pass, ref float top)
        {
            if (pass == null || !pass.Taken)
                return;
            pass.Taken = false;
            var system = pass.System;
            if (system == null)
                return;
            top = Mathf.Max(top, pass.Plume.Top);
            using (StackHost.TimePhase(PlumePhase.Buffers))
            {
                system.SetParticles(pass.Buffer, pass.Count);
                if (!pass.Tiled)
                {
                    if (pass.Wisps || pass.Air.Shape)
                        system.SetCustomParticleData(pass.Shape, ParticleSystemCustomData.Custom1);
                    system.SetCustomParticleData(pass.Extra, ParticleSystemCustomData.Custom2);
                }
            }
            if (!pass.Bounded)
                return;
            hasTileBounds = pass.Count > 0;
            if (!hasTileBounds)
                return;
            var pad = Vector3.one * (pass.Widest * Mathf.Max(1f, Look.Grow) * 0.5f);
            var low = WorldPoint(system, pass.Low) - pad;
            var high = WorldPoint(system, pass.High) + pad;
            tileBounds = new Bounds((low + high) * 0.5f, high - low);
        }
    }

    /// <summary>
    /// Ends the plumes' passes: last of the frame's Updates, before the
    /// engine moves the particles. One for each mod that draws plumes, made
    /// with its first plume.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    internal sealed class PlumePassEnd : MonoBehaviour
    {
        private static PlumePassEnd instance;
        private static int lastFrame = int.MinValue;

        /// <summary>Whether it will still have its turn this frame: it had one the last.</summary>
        internal static bool Runs => instance != null && lastFrame == Time.frameCount - 1;

        internal static void Ensure()
        {
            if (instance != null)
                return;
            var host = new GameObject("RealisticStackEffects.PlumePassEnd") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            instance = host.AddComponent<PlumePassEnd>();
        }

        private void Update()
        {
            lastFrame = Time.frameCount;
            ChimneyPlume.FinishPasses();
        }
    }
}
