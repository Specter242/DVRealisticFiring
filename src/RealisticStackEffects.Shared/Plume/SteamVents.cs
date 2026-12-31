using System;
using System.Collections.Generic;
using System.Linq;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
 internal sealed partial class SteamVents
    {
        // A parcel's drawn width over its mixture's: the puff's texture
        // shows this share of its quad.
        private const float VisibleShare = 0.6f;

        // The most parcels an engine's vents carry, and how long one lives
        // at most, s.
        private const int MostParcels = 2500;

        // As many parcels as an engine's vents carry without holding back,
        // at the highest smoke quality: past six tenths of it each source
        // leaves fewer, bigger parcels, down to a quarter as many at all of
        // it (every source blowing in a hard frost carried 1,800, and cost
        // 5 ms a frame on the laptop; 2026-11-10).
        private const int Budget = 800;
        private const float LongestLife = 90f;

        // A parcel fainter than this is not drawn; once it has shown and
        // fallen to half of it, it is gone.
        private const float Faint = 0.006f;

        // A parcel that never shows is dropped once the air mixed into it
        // passes this, kg a kg of steam.
        private const float NeverShown = 4000f;

        // Nor does one wait that long whose white, in this air, would have
        // formed already: past this many times the mixture its cloud is
        // thickest at, and at least this much air, kg a kg of steam.
        private const float PastThickest = 3f;
        private const float LeastMixed = 50f;

        // Under a tunnel's roof (TunnelRoof, TunnelSmoke): a parcel this far
        // along the bore from the stack takes the roof over the stack where
        // its own spot was never sampled (an engine standing in a tunnel
        // since it loaded), m.
        private const float RoofAlongEngine = 40f;

        // Fewer, bigger parcels as the steam spreads: at each of these ages,
        // s, half of them fade out over this share of it more while the
        // rest take up their steam, so a long streamer on a frosty day is
        // not thousands of parcels. Which half, by each parcel's seed.
        private static readonly float[] Thinning = { 0.8f, 2.5f, 6f, 14f, 30f };
        private const float ThinningOver = 0.4f;

        private const float SlowestShare = 0.4f;

        // A parcel that takes up a faded one's steam is drawn its breadth
        // to this power wider (a half would keep the puff's whole area, and
        // made a steady jet's old steam too broad; a third is its mass alone).
        private const float BreadthWidth = 0.4f;

        // A fast jet crosses its first meters in a frame or two, and at a
        // slow source's rate left them empty: a safety valve's steam showed
        // only as blobs well above it. It leaves as more, smaller parcels,
        // twice as many for each doubling of its speed over this, m/s, up to
        // as many doublings as there are ages here, s, at each of which half
        // fade out as above.
        private static readonly float[] EarlyThinning = { 0.04f, 0.12f, 0.35f };
        private const float SlowJet = 55f;

        // A parcel is drawn as a puff until this old, s, however thin: a
        // thin parcel drawn as a wisp from the pipe showed as loose curls.
        private const float PuffUntil = 1.2f;
        private const float WispBy = 3f;

        // Steam's color: the plume's own white.
        private static readonly Color White = new Color(0.92f, 0.92f, 0.93f, 1f);

        // How long a parcel takes to turn from a rolling puff to a wisp at
        // the look's ages (PlumeLook.WispAgeFrom), s.
        private const float WispTime = 5f;

        // The ground under the engine: this far below its origin, m (the
        // rail's head is about the origin); a parcel's middle stays this
        // share of its width above it.
        private const float GroundBelow = 0.15f;
        private const float GroundClearance = 0.35f;

        // A stock source with no game value found to size it (the cylinder
        // cocks, which their own reader pulses with the stroke) counts as
        // blowing its hardest at the fastest start speed its driver has given
        // it; softer in proportion, no less than this.
        private const float LeastStrength = 0.35f;

        // A worn gland weeps at its hardest with this much steam in the
        // chest, bar gauge, as the cylinders' drains do; a fitting's seat at
        // its most from this much in the boiler. The game's own leaks are at
        // their most at the pressure its reader has them (12 bar absolute).
        private const float GlandFullPressure = 12f;
        private const float WeepFullPressure = 6f;
        private const float LeakFullPressure = 11f;

        // A piston rod's gland from its cylinder's rear drain cock, m: up to
        // the cylinder's middle and back past its cover; the valve's stem
        // above it.
        private const float GlandUp = 0.5f;
        private const float GlandBack = 0.3f;
        private const float ValveUp = 1.05f;

        private sealed class Source
        {
            public string Name;
            public VentKind Kind;
            public VentSpec Spec;
            public Transform Anchor;
            public ParticleSystem[] Stock = new ParticleSystem[0];
            public ParticleSystemRenderer[] Hidden = new ParticleSystemRenderer[0];
            public bool[] WasEnabled = new bool[0];
            public Func<float> Strength;
            // The game's value that sizes its stock effect, as its particle
            // controller takes it, 0 to 1 (VentDrive); null where none was found.
            public Func<float> Driven;
            public string DrivenBy;
            public float FastestSeen;
            public float Due;
            public float Test = -1f;
            public float Now;
        }

        private struct Parcel
        {
            public Vector3 Position;
            public Vector3 Direction;
            public Vector3 Wander;
            public IdleWisp Idle;
            public float Continuous;
            public float Speed;
            public float Bore;
            public float Age;
            public float Travel;
            public float Mass;
            public float Ambient;
            // How far it is out of the weather's wind, in a tunnel (TunnelSmoke.Shelter).
            public float Shelter;
            public float Hard;
            public float Share;
            public int Early;
            public float ClearCore;
            public uint Seed;
            public bool Shown;
            public SteamCloud Cloud;
            // Drawn before the plume, as behind it from the eye (PlumeOrder), once placed.
            public bool Behind;
            public bool Placed;
            // Precomputed seed constants (avoids 7 Hash() calls per parcel per frame)
            public float WispRowPhase;
            public float TurnFrom;
            public float TurnWay;
            public float RollFrom;
            public float RollPace;
            public float PuffRand;
            public float PuffMirror;
        }

        private readonly List<Source> sources = new List<Source>();
        private Parcel[] parcels = new Parcel[256];
        private int count;
        private ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[256];
        private readonly List<Vector4> shapeData = new List<Vector4>();
        private readonly List<Vector4> extraData = new List<Vector4>();
        // Those behind the plume, for their own system.
        private ParticleSystem.Particle[] behindBuffer = new ParticleSystem.Particle[256];
        private ParticleSystem.Particle[] frontBuffer = new ParticleSystem.Particle[256];
        private readonly List<Vector4> behindShape = new List<Vector4>();
        private readonly List<Vector4> behindExtra = new List<Vector4>();
        private readonly List<Vector4> tileShape = new List<Vector4>();
        private readonly List<Vector4> tileExtra = new List<Vector4>();
        // The plume's line this pass, in the parcels' space: the stack's
        // lip, then its middle at each age, as far as the engine's steam
        // reaches (the youngest this many, half a second apart). Then each
        // piece of it from the eye: its start, its length along, and their
        // products, worked out once a pass for every parcel's look.
        private const int LinePoints = 32;
        private readonly Vector3[] plumeLine = new Vector3[LinePoints];
        private readonly Vector3[] lineFrom = new Vector3[LinePoints];
        private readonly Vector3[] lineStep = new Vector3[LinePoints];
        private readonly float[] lineFromSq = new float[LinePoints];
        private readonly float[] lineFromStep = new float[LinePoints];
        private readonly float[] lineStepSq = new float[LinePoints];
        private int pass;
        private Vector3 idleWind;
        private readonly Dictionary<long, SteamCloud> clouds = new Dictionary<long, SteamCloud>();
        private PlumeAir cloudsAir;
        private TrainCar car;
        private SteamClearance clearance;
        private GameObject root;
        private GameObject behindRoot;
        private int puffs = 8;
        private VentUploadState uploadState;

        // Places of the mod's own on the engine, removed with it.
        private readonly List<GameObject> anchors = new List<GameObject>();

        // The steam chest's pressure, bar gauge, once the engine's own sources are added.
        private Func<float> chestPressure;

        // Under a roof in the last frame: how many parcels, and how near the
        // nearest's middle came to the roof and to a wall, m.
        private int roofed;
        private float nearestRoof;
        private float nearestWall;

        /// <summary>The particle system the parcels are drawn by: those in front of the plume from the eye, and any with no plume to sort against.</summary>
        public ParticleSystem Drawn { get; private set; }

 public ParticleSystem Behind { get; private set; }

        /// <summary>Whether <paramref name="renderer"/> is one of the two that draw the parcels.</summary>
        public bool Draws(Renderer renderer) =>
            renderer != null && (Drawn != null && renderer.gameObject == Drawn.gameObject || Behind != null && renderer.gameObject == Behind.gameObject);

        /// <summary>The parcels as particles, the first <see cref="Count"/> of them, for the plume's volume.</summary>
        public ParticleSystem.Particle[] Buffer => buffer;
        public int Count { get; private set; }
        internal List<Vector4> TileShapeData => tileShape;
        internal List<Vector4> TileExtraData => tileExtra;
        internal Transform SimSpace => Drawn != null ? PlumeVolume.SpaceOf(Drawn) : null;

        /// <summary>What was found, for the log.</summary>
        public string Setup { get; private set; } = "";

        // What Work needs of a frame, as Begin found it.
        private struct Frame
        {
            public bool Moving;
            public float Elapsed;
            public Vector3 Wind;
            public Vector3 Weather;
            public Vector3 CarVelocity;
            public PlumeAir Air;
            public float Mixing;
            public PlumeLook Look;
            public bool HasSpace;
            public Matrix4x4 ToWorld;
            public Matrix4x4 ToLocal;
            public SteamClearance Body;
            public Matrix4x4 PreviousToCar, ToCar, FromCar;
            public float Ground;
            public TunnelRoof Roof;
            public bool Tiled;
            // The plume to sort against (null: none), and in the parcels'
            // space its stack's lip and the eye.
            public PlumeAloft Plume;
            public Vector3 Lip;
            public Vector3 Eye;
        }

        private Frame frame;
        // How many of the parcels are drawn in front of the plume and behind it.
        private int front;
        private int behind;

        /// <summary>
        /// Starts a frame: new parcels from every source that blows, for
        /// <see cref="Work"/> to move, mix, and draw every parcel, and
        /// <see cref="Show"/> to put them up. <paramref name="wind"/> is the
        /// air's velocity, <paramref name="weather"/> the weather's part of
        /// it (none in a tunnel), and <paramref name="carVelocity"/> the engine's,
        /// in the world; <paramref name="share"/> the share of parcels drawn
        /// at the player's smoke quality; <paramref name="look"/> the test
        /// bed's.
        /// </summary>
        public void Begin(float dt, Vector3 wind, Vector3 weather, Vector3 carVelocity, PlumeAir air, float share, PlumeLook look, TunnelRoof roof = null,
            PlumeAloft plume = null, Vector3? eye = null, Vector3 lip = default)
        {
            frame.Moving = false;
            if (Drawn == null || dt <= 0f)
                return;
            RefreshCocks();
            var space = PlumeVolume.SpaceOf(Drawn);
            pass++;
            var idleStrength = IdleWisp.Strength(look.IdleWisps, carVelocity.magnitude);
            idleWind = Vector3.ClampMagnitude(weather, 3f) * Mathf.Clamp01(look.LocalGusts);
            // Fewer from every source as the engine's parcels near their budget.
            var quality = Mathf.Clamp(share, 0.25f, 1f);
            var load = count / (Budget * quality);
            var throttle = Mathf.Lerp(1f, 0.25f, Mathf.InverseLerp(0.6f, 1f, load));
            foreach (var source in sources)
            {
                if (source.Anchor == null)
                    continue;
                var strength = StrengthOf(source) * Mathf.Max(0f, look.VentStrength);
                source.Now = strength;
                if (!(strength > 0.01f))
                {
                    source.Due = 0f;
                    continue;
                }
                var early = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(1f, source.Spec.Speed / SlowJet), 2f)), 0, EarlyThinning.Length);
                // The dynamo crosses the first handspan between samples.
                // Split its flow at the nozzle and merge it back at 0.35 s
                // using the same budget and thinning as the faster jets.
                if (source.Kind == VentKind.Dynamo && idleStrength > 0.5f)
                    early = 1;
                var cloud = CloudFor(air, source.Spec.Wetness);
                // Steam that makes no white at all in this air is not drawn.
                if (!(cloud.Thickness > 0f))
                {
                    source.Due = 0f;
                    continue;
                }
                var rate = source.Spec.Rate * Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(strength)) * quality * (1 << early) * throttle;
                // Slow continuous leaks need closely spaced samples at cab
                // distance. Split the same flow between them. Leave the burst
                // rate of the actual relief, whistle and pump strokes alone.
                var detail = 0f;
                if ((source.Kind == VentKind.FittingWeep || source.Kind == VentKind.Weep) && eye.HasValue)
                {
                    var distance = (eye.Value - source.Anchor.position).magnitude;
                    detail = (1f - Mathf.InverseLerp(10f, 30f, distance)) * Mathf.Clamp01(look.WeepDetail);
                    rate = Mathf.Lerp(rate, 24f * Mathf.Sqrt(quality) * throttle, detail);
                }
                var mass = source.Spec.Flow * strength / rate;
                // Less steam through the same opening at the same speed: a
                // narrower jet.
                var bore = source.Spec.Bore * Mathf.Sqrt(Mathf.Clamp01(strength));
                source.Due += rate * dt;
                var emitted = (int)source.Due;
                source.Due -= emitted;
                if (emitted == 0)
                    continue;
                var continuous = idleStrength * (source.Kind == VentKind.Dynamo ? 1f : detail);
                // From a nozzle in a tunnel, none of the weather's wind.
                var anchor = source.Anchor.position;
                var shelter = roof != null && roof.InBore(space != null ? space.InverseTransformPoint(anchor) : anchor) ? 1f : 0f;
                var past = wind - weather * shelter - carVelocity;
                for (var i = 0; i < emitted && count < MostParcels; i++)
                {
                    // Preserve the spacing across frame boundaries even when
                    // only one sample is due every few frames.
                    var lead = detail > 0f || continuous > 0f ? (source.Due + i) / rate : dt * (i + UnityEngine.Random.value) / emitted;
                    Emit(source, mass, bore, cloud, past, shelter, carVelocity, lead, dt, space, strength, early, detail, continuous);
                }
            }

            var tiled = PlumeTileRenderer.Active;
            var sorted = !tiled && plume != null && eye.HasValue && Behind != null;
            // The old endpoint belongs to the previous pose in particle
            // space. Composing before the world origin shifts keeps the
            // sweep short through a shift, including on curves.
            var previousToCar = frame.ToCar * frame.ToWorld;
            frame = new Frame
            {
                Moving = true,
                Elapsed = dt,
                Wind = wind,
                Weather = weather,
                CarVelocity = carVelocity,
                Air = air,
                Mixing = Mathf.Max(0f, look.VentMixing),
                Look = look,
                HasSpace = space != null,
                ToWorld = space != null ? space.localToWorldMatrix : Matrix4x4.identity,
                ToLocal = space != null ? space.worldToLocalMatrix : Matrix4x4.identity,
                PreviousToCar = previousToCar,
                Ground = car != null ? car.transform.position.y - GroundBelow : float.NegativeInfinity,
                Roof = roof != null && roof.HasAny ? roof : null,
                Tiled = tiled,
                Plume = sorted ? plume : null,
                Lip = sorted && space != null ? space.InverseTransformPoint(lip) : lip,
                Eye = sorted ? space != null ? space.InverseTransformPoint(eye.Value) : eye.Value : Vector3.zero,
            };
            if (clearance != null && car != null)
            {
                var shift = CabPosition.Shift(car);
                frame.Body = clearance;
                frame.ToCar = Matrix4x4.Translate(-shift) * car.transform.worldToLocalMatrix;
                frame.FromCar = car.transform.localToWorldMatrix * Matrix4x4.Translate(shift);
            }
        }

        /// <summary>Whether the frame begun needs nothing of the plume's own pass: not where its parcels are sorted against it.</summary>
        public bool Alone => frame.Plume == null;

        /// <summary>
        /// Moves, mixes and draws every parcel, once the plume it is sorted
        /// against has had its pass: on a worker, so with nothing asked of
        /// Unity's main-thread parts.
        /// </summary>
        public void Work()
        {
            if (!frame.Moving)
                return;
            front = behind = 0;
            roofed = 0;
            nearestRoof = float.PositiveInfinity;
            nearestWall = float.PositiveInfinity;
            tileShape.Clear();
            tileExtra.Clear();
            shapeData.Clear();
            extraData.Clear();
            behindShape.Clear();
            behindExtra.Clear();
            if (count == 0)
            {
                Count = 0;
                return;
            }

            var tiled = frame.Tiled;
            var look = frame.Look;
            // The plume's line and the eye, in the parcels' space (the cloud's own).
            var lineCount = 0;
            var eyeIn = frame.Eye;
            if (frame.Plume != null)
            {
                plumeLine[0] = frame.Lip;
                lineCount = 1 + frame.Plume.Middles(plumeLine, 1);
                for (var k = 0; k < lineCount; k++)
                {
                    var a = plumeLine[k] - eyeIn;
                    var u = k + 1 < lineCount ? plumeLine[k + 1] - plumeLine[k] : Vector3.zero;
                    lineFrom[k] = a;
                    lineStep[k] = u;
                    lineFromSq[k] = a.sqrMagnitude;
                    lineFromStep[k] = Vector3.Dot(a, u);
                    lineStepSq[k] = u.sqrMagnitude;
                }
            }

            var kept = 0;
            for (var i = 0; i < count; i++)
            {
                // In its place, and drawn straight into the buffer: copied
                // out and back, each parcel and its particle cost as much
                // again as its working out.
                ref var parcel = ref parcels[i];
                if (!Advance(ref parcel, frame.Elapsed, frame.Wind, frame.Weather, frame.CarVelocity, frame.Air, frame.Mixing, look,
                        frame.HasSpace, in frame.ToWorld, in frame.ToLocal, frame.Ground, frame.Roof, out buffer[kept]))
                    continue;
                if (!tiled)
                {
                    // Before the plume or after it: placed as it leaves, then
                    // looked at again every eighth pass.
                    if (lineCount == 0)
                        parcel.Behind = parcel.Placed = false;
                    else if (!parcel.Placed || ((parcel.Seed + (uint)pass) & 7u) == 0u)
                    {
                        parcel.Behind = BehindPlume(parcel.Position, eyeIn, lineCount, parcel.Placed && parcel.Behind);
                        parcel.Placed = true;
                    }
                }
                if (kept != i)
                    parcels[kept] = parcel;
                kept++;
            }
            count = kept;
            Count = kept;
            var ventRollRate = look.RollRate * look.VentRoll;
            var rollSlows = look.RollSlows;
            var wispSpin = look.WispSpin;
            var wispSpinEase = look.WispSpinEase;
            var ventEdge = look.VentEdge;
            if (tiled)
            {
                for (var i = 0; i < kept; i++)
                {
                    ref var parcel = ref parcels[i];
                    ref var particle = ref buffer[i];
                    var age = parcel.Age;
                    var turned = wispSpinEase > 0f ? wispSpinEase * Mathf.Log(1f + age / wispSpinEase) : age;
                    tileShape.Add(new Vector4(parcel.WispRowPhase, parcel.TurnFrom + parcel.TurnWay * wispSpin * turned,
                        parcel.Hard, Mathf.Clamp01(age * (1f / WispTime))));
                    var puff = Mathf.Min(puffs - 1, Mathf.Floor(parcel.PuffRand * puffs)) + parcel.PuffMirror;
                    var roll = parcel.RollFrom + PlumeAloft.Rolled(age, ventRollRate, rollSlows) * parcel.RollPace;
                    var alpha = particle.startColor.a * (1f / 255f);
                    var thick = PuffWeight(alpha, age, parcel.Continuous);
                    tileExtra.Add(new Vector4(thick, ventEdge, roll, puff));
                }
                return;
            }
            if (frontBuffer.Length < buffer.Length)
            {
                frontBuffer = new ParticleSystem.Particle[buffer.Length];
                behindBuffer = new ParticleSystem.Particle[buffer.Length];
            }
            for (var i = 0; i < kept; i++)
            {
                ref var parcel = ref parcels[i];
                ref var particle = ref buffer[i];
                var shapes = parcel.Behind ? behindShape : shapeData;
                var extras = parcel.Behind ? behindExtra : extraData;
                if (parcel.Behind)
                    behindBuffer[behind++] = particle;
                else
                    frontBuffer[front++] = particle;
                var age = parcel.Age;
                var turned = wispSpinEase > 0f ? wispSpinEase * Mathf.Log(1f + age / wispSpinEase) : age;
                var s = new Vector4(parcel.WispRowPhase, parcel.TurnFrom + parcel.TurnWay * wispSpin * turned,
                    parcel.Hard, Mathf.Clamp01(age * (1f / WispTime)));
                var puff = Mathf.Min(puffs - 1, Mathf.Floor(parcel.PuffRand * puffs)) + parcel.PuffMirror;
                var roll = parcel.RollFrom + PlumeAloft.Rolled(age, ventRollRate, rollSlows) * parcel.RollPace;
                var alpha = particle.startColor.a * (1f / 255f);
                var thick = PuffWeight(alpha, age, parcel.Continuous);
                var e = new Vector4(thick, ventEdge, roll, puff);
                shapes.Add(s);
                extras.Add(e);
                tileShape.Add(s);
                tileExtra.Add(e);
            }
        }

        /// <summary>Puts up the parcels as the frame's <see cref="Work"/> left them.</summary>
        public void Show()
        {
            if (!frame.Moving)
                return;
            frame.Moving = false;
            if (uploadState.TakeFront(front))
            {
                Drawn.SetParticles(frontBuffer, front);
                Drawn.SetCustomParticleData(shapeData, ParticleSystemCustomData.Custom1);
                Drawn.SetCustomParticleData(extraData, ParticleSystemCustomData.Custom2);
            }
            if (Behind != null && uploadState.TakeBehind(behind))
            {
                Behind.SetParticles(behindBuffer, behind);
                Behind.SetCustomParticleData(behindShape, ParticleSystemCustomData.Custom1);
                Behind.SetCustomParticleData(behindExtra, ParticleSystemCustomData.Custom2);
            }
        }

        // Whether a parcel at <paramref name="position"/> is behind the plume
        // from the eye: farther than the plume's line is where the line of
        // sight to the parcel passes it nearest, which is where the two
        // overlap on the screen.
        private bool BehindPlume(Vector3 position, Vector3 eye, int lineCount, bool was)
        {
            var to = position - eye;
            var depth = to.magnitude;
            if (depth < 1e-3f)
                return false;
            var sight = to / depth;
            var nearest = float.MaxValue;
            var plumeDepth = 0f;
            for (var k = 0; k < lineCount; k++)
            {
                // The line's piece from this point to the next: where on it
                // the line of sight passes nearest, how far along the sight
                // that is, and how far off it (squared).
                var a = lineFrom[k];
                var u = lineStep[k];
                var ad = a.x * sight.x + a.y * sight.y + a.z * sight.z;
                var ud = u.x * sight.x + u.y * sight.y + u.z * sight.z;
                var across = lineStepSq[k] - ud * ud;
                var t = across > 1e-6f ? Mathf.Clamp01((ad * ud - lineFromStep[k]) / across) : 0f;
                var along = ad + ud * t;
                if (along <= 0f)
                    continue;
                var off = lineFromSq[k] + t * (2f * lineFromStep[k] + t * lineStepSq[k]) - along * along;
                if (off < nearest)
                {
                    nearest = off;
                    plumeDepth = along;
                }
            }
            return nearest < float.MaxValue && PlumeOrder.Behind(was, depth, plumeDepth);
        }

        private void Emit(Source source, float mass, float bore, SteamCloud cloud, Vector3 past, float shelter, Vector3 carVelocity, float lead, float dt,
            Transform space, float strength, int early, float detail, float continuous)
        {
            if (count >= parcels.Length)
            {
                Array.Resize(ref parcels, Mathf.Min(MostParcels, parcels.Length * 2));
                Array.Resize(ref buffer, parcels.Length);
            }
            var anchor = source.Anchor;
            var shape = source.Stock.Length > 0 && source.Stock[0] != null ? source.Stock[0].shape : default;
            // A leak's system is a ball over the boiler: anywhere in it, and
            // out from its middle.
            var scattered = source.Kind == VentKind.Leak && source.Stock.Length > 0;
            var local = scattered ? Vector3.Scale(UnityEngine.Random.insideUnitSphere * Mathf.Max(0.01f, shape.radius), shape.scale) : Vector3.zero;
            var from = anchor.TransformPoint((source.Stock.Length > 0 ? shape.position : Vector3.zero) + local);
            var axis = scattered && local.sqrMagnitude > 1e-6f ? anchor.TransformDirection(local.normalized) : anchor.forward;
            var scatter = 1f - 0.7f * detail;
            var way = (axis + UnityEngine.Random.insideUnitSphere * (source.Spec.Spread * scatter)).normalized;
            // Through the air: its own speed and the engine's against the wind.
            var through = way * source.Spec.Speed - past;
            var speed = through.magnitude;
            // Left that long ago in this frame, the engine that far back.
            var world = from - carVelocity * lead;
            var seed = (uint)UnityEngine.Random.Range(int.MinValue, int.MaxValue);
            var parcel = new Parcel
            {
                Position = space != null ? space.InverseTransformPoint(world) : world,
                Direction = speed > 1e-3f ? through / speed : way,
                Wander = UnityEngine.Random.onUnitSphere * scatter,
                Continuous = continuous,
                Idle = continuous > 0f ? new IdleWisp(Time.time - lead) : default,
                Speed = speed,
                Bore = bore,
                // It is moved this frame as every parcel is: by then it has
                // been out for the part of the frame since it left.
                Age = lead - dt,
                Mass = mass,
                Early = early,
                // Keep successive samples of a steady jet in order near
                // the nozzle. A pulsed jet still leaves a slow fringe.
                Share = Mathf.Lerp(1f - (1f - SlowestShare) * UnityEngine.Random.value * UnityEngine.Random.value,
                    0.75f, continuous * 0.85f),
                // The clear core is the valve's own, however far it is open.
                ClearCore = source.Spec.Clear * source.Spec.Bore,
                Hard = 0.6f * Mathf.Clamp01(strength * Mathf.InverseLerp(10f, VentSpec.Sonic, source.Spec.Speed)),
                Seed = seed,
                Cloud = cloud,
                Shelter = shelter,
                WispRowPhase = PlumeAloft.WispRow(seed) + 0.49f * PlumeAloft.WispPhase(seed),
                TurnFrom = unchecked((seed ^ 0x9e3779b9u) * 2654435761u) / 4294967296f * 2f * Mathf.PI,
                TurnWay = 2f * (unchecked((seed ^ 0x7f4a7c15u) * 2654435761u) / 4294967296f) - 1f,
                RollFrom = Hash(seed ^ 0x1b56c4e9u),
                RollPace = 0.7f + 0.6f * Hash(seed ^ 0x2545f491u),
                PuffRand = Hash(seed ^ 0x68e31da4u),
                PuffMirror = Hash(seed ^ 0xb5297a4du) < 0.5f ? 0.5f : 0f,
            };
            parcels[count++] = parcel;
        }

        // A little leak may have dispersed before a full jet even starts
        // to fray. Keep the root solid, then reveal its strands sooner.
        private static float PuffWeight(float alpha, float age, float continuous)
        {
            var from = Mathf.Lerp(PuffUntil, 0.12f, continuous);
            var to = Mathf.Lerp(WispBy, 0.7f, continuous);
            var puff = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(from, to, age));
            return Mathf.Max(alpha * (1f - 0.8f * continuous), puff);
        }

        // A parcel a frame on, and as it is drawn; false once it is gone.
        private bool Advance(ref Parcel parcel, float dt, Vector3 wind, Vector3 weather, Vector3 carVelocity, PlumeAir air, float mixing, PlumeLook look,
            bool hasSpace, in Matrix4x4 toWorld, in Matrix4x4 toLocal, float ground, TunnelRoof roof, out ParticleSystem.Particle particle)
        {
            particle = default;
            bool emitted = parcel.Age <= 0f;
            parcel.Age += dt;
            if (parcel.Age > LongestLife)
                return false;
            // In a tunnel no weather's wind blows, changing over at a portal.
            // The roof over it looked up once, for the shelter and the bore's air below.
            var found = false;
            var foundRoof = default(TunnelRoof.Sample);
            var inBore = false;
            if (roof != null)
            {
                found = roof.TryFind(parcel.Position, out foundRoof);
                inBore = found ? !foundRoof.Hall : roof.RunsOver(parcel.Position);
            }
            parcel.Shelter = TunnelSmoke.Shelter(parcel.Shelter, inBore, dt);
            wind -= weather * parcel.Shelter;
            var airSpeed = new Vector2(wind.x, wind.z).magnitude;
            // Mixed as the jet's axis is at its age; gone its own share of the way.
            var axis = VentSteam.Travel(parcel.Age, parcel.Speed, parcel.Bore);
            var travel = parcel.Share * axis;
            var step = travel - parcel.Travel;
            parcel.Travel = travel;
            var mass = parcel.Mass;
            // The steam the parcels that fade hand on: at the nozzle as
            // mass, so a jet's first meters are as thick as its steam;
            // later as breadth, so a puff keeps its spread as it coarsens
            // (as mass, a puff from one stroke shrank to a few blobs).
            var breadth = 1f;
            for (var stage = EarlyThinning.Length - parcel.Early; stage < EarlyThinning.Length; stage++)
            {
                var from = EarlyThinning[stage];
                if (parcel.Age <= from)
                    break;
                var over = Mathf.SmoothStep(0f, 1f, (parcel.Age - from) / (ThinningOver * from));
                mass *= ((parcel.Seed >> (stage + 12)) & 1u) == 0u ? 1f + over : 1f - over;
            }
            for (var stage = 0; stage < Thinning.Length; stage++)
            {
                var from = Thinning[stage];
                if (parcel.Age <= from)
                    break;
                var over = Mathf.SmoothStep(0f, 1f, (parcel.Age - from) / (ThinningOver * from));
                breadth *= ((parcel.Seed >> (stage + 3)) & 1u) == 0u ? 1f + over : 1f - over;
            }
            if (!(mass > 1e-9f) || !(breadth > 1e-3f))
                return false;
            var jet = VentSteam.JetDilution(axis, parcel.Bore) * mixing;
            var dilution = jet + parcel.Ambient;
            var size = VentSteam.Size(mass, dilution);
            var growth = VentSteam.AmbientGrowth(airSpeed, mixing);
            parcel.Ambient += VentSteam.AmbientMixing(dilution, size, growth) * dt;
            dilution = jet + parcel.Ambient;
            size = VentSteam.Size(mass, dilution);
            var liquid = parcel.Cloud.Liquid(dilution);
            var opacity = VentSteam.Opacity(mass, liquid, size, look.VentDensity) * VentSteam.Formed(travel, 1f, parcel.ClearCore * look.VentClear) * Mathf.Min(1f, breadth);
            if (opacity >= Faint)
                parcel.Shown = true;
            else if (parcel.Shown ? opacity < 0.5f * Faint
                         : dilution > NeverShown || dilution > Mathf.Max(LeastMixed, PastThickest * parcel.Cloud.ThickestDilution))
                return false;

            // Under a tunnel's roof the air is the bore's: along it only, and
            // pushed along by a train in it.
            var under = Roofed(roof, parcel.Position, found, foundRoof, out var tunnel);
            if (under)
            {
                var along = tunnel.Along * Vector3.Dot(wind, tunnel.Along);
                if (tunnel.Hall)
                    along = wind * TunnelSmoke.HallWindShare;
                else if (roof.OverStack is TunnelRoof.Sample bore && !bore.Hall)
                    along += (tunnel.Along * Vector3.Dot(carVelocity, tunnel.Along) - along) * TunnelSmoke.PistonShare;
                wind = along;
            }

            var rise = VentSteam.Rise(VentSteam.Excess(air.Temperature, dilution, liquid), air.Temperature, size) * look.VentRise;
            if (parcel.Continuous > 0f && !under && !inBore)
            {
                var roll = parcel.Continuous * (1f - parcel.Shelter) * Mathf.SmoothStep(0f, 1f, parcel.Age / 0.35f)
                         * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.65f, 1.6f, parcel.Age));
                var drift = roll * parcel.Idle.Drift;
                wind += idleWind * drift;
                rise *= 1f - 0.65f * drift;
                opacity *= 1f - 0.5f * roll * parcel.Idle.Stretch;
            }
            var move = parcel.Direction * step + (wind + Vector3.up * rise + parcel.Wander * (0.5f * growth)) * dt;
            var previousWorld = hasSpace ? toWorld.MultiplyPoint3x4(parcel.Position) : parcel.Position;
            var world = previousWorld + move;
            // Along the ground, not through it.
            var floor = ground + GroundClearance * size;
            if (world.y < floor)
            {
                world.y = floor;
                if (parcel.Direction.y < 0f)
                {
                    var level = new Vector3(parcel.Direction.x, 0f, parcel.Direction.z);
                    parcel.Direction = level.sqrMagnitude > 1e-6f ? level.normalized : parcel.Direction;
                }
            }
            var drawn = size * Mathf.Pow(breadth, BreadthWidth) * look.VentFill / VisibleShare;
            if (frame.Body != null)
            {
                // Newborns left partway through the frame. Undo exactly
                // the lead applied at Emit to start at the nozzle.
                var start = emitted ? frame.ToCar.MultiplyPoint3x4(previousWorld + carVelocity * parcel.Age)
                                    : frame.PreviousToCar.MultiplyPoint3x4(parcel.Position);
                var end = frame.ToCar.MultiplyPoint3x4(world);
                var direction = frame.ToCar.MultiplyVector(parcel.Direction);
                if (frame.Body.Slide(start, ref end, ref direction, size))
                {
                    world = frame.FromCar.MultiplyPoint3x4(end);
                    parcel.Direction = frame.FromCar.MultiplyVector(direction);
                }
                drawn = frame.Body.DrawWidth(end, drawn);
            }
            parcel.Position = hasSpace ? toLocal.MultiplyPoint3x4(world) : world;
            if (under)
            {
                // Up to the roof and no higher, then along it; between the
                // walls, a jet that meets one turned along the bore.
                var cap = TunnelSmoke.Cap(tunnel.Point.y, size, float.NegativeInfinity);
                if (parcel.Position.y > cap)
                {
                    parcel.Position.y = cap;
                    if (parcel.Direction.y > 0f)
                        parcel.Direction = Turned(parcel.Direction, Vector3.up, tunnel.Along, parcel.Seed);
                }
                var side = Vector3.Dot(parcel.Position - tunnel.Point, tunnel.Across);
                var reach = tunnel.Hall ? float.PositiveInfinity : TunnelSmoke.WallReach(size);
                if (Mathf.Abs(side) > reach)
                {
                    var wall = Mathf.Sign(side);
                    parcel.Position -= tunnel.Across * (side - wall * reach);
                    if (wall * Vector3.Dot(parcel.Direction, tunnel.Across) > 0f)
                        parcel.Direction = Turned(parcel.Direction, tunnel.Across, tunnel.Along, parcel.Seed);
                }
                if (tunnel.Hall)
                    drawn = TunnelRoof.FitUnderRoof(drawn, tunnel.Point.y - parcel.Position.y);
                else
                {
                    drawn = Mathf.Min(drawn, TunnelSmoke.WidestParticle);
                    nearestWall = Mathf.Min(nearestWall, TunnelSmoke.HalfWidth - Mathf.Abs(Vector3.Dot(parcel.Position - tunnel.Point, tunnel.Across)));
                }
                roofed++;
                nearestRoof = Mathf.Min(nearestRoof, tunnel.Point.y - parcel.Position.y);
            }

            var color = White;
            color.a = opacity;
            particle.position = parcel.Position;
            particle.startSize = drawn;
            particle.startColor = color;
            particle.randomSeed = parcel.Seed;
            particle.startLifetime = 2f * LongestLife;
            particle.remainingLifetime = 2f * LongestLife - parcel.Age;
            particle.velocity = Vector3.zero;
            return true;
        }

        // The roof over a parcel: its own spot's, or the stack's for one
        // beside the engine where no sample was left.
        private static bool Roofed(TunnelRoof roof, Vector3 position, bool found, TunnelRoof.Sample foundRoof, out TunnelRoof.Sample over)
        {
            over = foundRoof;
            if (roof == null)
                return false;
            if (found)
                return true;
            if (!(roof.OverStack is TunnelRoof.Sample stack) || stack.Hall)
                return false;
            var offset = position - stack.Point;
            if (Mathf.Abs(Vector3.Dot(offset, stack.Along)) > RoofAlongEngine || Mathf.Abs(Vector3.Dot(offset, stack.Across)) > TunnelSmoke.HalfWidth + 3f)
                return false;
            over = stack;
            return true;
        }

        // A jet's way once it meets the roof or a wall: what is left of it
        // off that face, or along the bore, either way by its seed, when it
        // met the face head on.
        private static Vector3 Turned(Vector3 way, Vector3 face, Vector3 along, uint seed)
        {
            var left = way - face * Vector3.Dot(way, face);
            if (left.sqrMagnitude < 0.04f)
                left = along * ((seed & 0x100000u) == 0u ? 1f : -1f);
            return left.normalized;
        }

        private static float Hash(uint x)
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return (x & 0xffffff) / (float)0x1000000;
        }

        /// <summary>The sources and what they are doing, for the test bed's readout and the log.</summary>
        public string Readout() =>
            $"vents: {Count} parcels, {(Behind != null ? Behind.particleCount : 0)} drawn behind the plume; " + string.Join(", ", sources.Where(s => s.Now > 0.01f).Select(s => $"{s.Kind} {s.Now:F2}"))
            + (roofed > 0 ? System.FormattableString.Invariant($"; under a roof {roofed}, the nearest {nearestRoof:F2} m under it and {nearestWall:F2} m off a wall") : "");
    }
}
