using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
    internal sealed partial class ChimneyPlume
    {
        // The fire's smoke as the plume takes it, with the engine's exhaust:
        // the smokebox's flow less the stack's natural draft, and a well-set
        // fire's haze riding in the beats by how clear the stack is.
        private PlumeInputs FireInputs()
        {
            stackHeat = fireNow.Heat;
            var total = totalFlow.Value;
            return new PlumeInputs
            {
                ExhaustPressure = EngineBeats.HardestPressure(engines),
                TotalFlowNormalized = float.IsNaN(fireNow.NaturalFlow) ? total : Mathf.Max(0f, total - fireNow.NaturalFlow),
                Soot = fireNow.Soot,
                FireOn = fireNow.FireOn,
                FireboxGas = fireNow.FireboxGas,
                FireboxSmokeOut = fireNow.FireboxSmokeOut,
                ClearStack = fireNow.ClearStack,
                PuffHaze = PlumeModel.WellFiredHaze(tuning, fireNow.ClearStack),
                HeatShare = Mathf.Clamp01(fireNow.Heat / Mathf.Max(1f, fireNow.MostHeat)),
            };
        }

#if !PUBLIC_RELEASE
        // The test bed's stack in place of the fire and engine.
        private PlumeInputs TestInputs(StackTest test)
        {
            stackHeat = test.FireOn ? Mathf.Clamp01(test.Heat) * fireNow.MostHeat : 0f;
            return new PlumeInputs
            {
                ExhaustPressure = test.Exhaust,
                TotalFlowNormalized = test.Flow,
                Soot = test.FireOn ? test.Soot : 0f,
                FireOn = test.FireOn,
                FireboxGas = test.FireOn ? test.Gas : 0f,
                ClearStack = test.Clear,
                PuffHaze = PlumeModel.WellFiredHaze(tuning, test.Clear),
                HeatShare = test.FireOn ? Mathf.Clamp01(test.Heat) : 0f,
            };
        }
#endif

        // The white the stack's steam makes in the air (SteamCloud): its
        // flue gas, the air through the fire over the steam up the stack, a
        // share of it mixing with the beats' steam before the air; the
        // exhaust's water from the cylinders' walls; and the stack's buoyancy.
        private void Weather(ref PlumeInputs inputs, float dt)
        {
            float steam, through, wet, blower;
#if !PUBLIC_RELEASE
            if (testing != null)
            {
                var engineMax = exhaustSim != null ? exhaustSim.engineMaxFlowReader.Value : 5f;
                steam = Mathf.Max(0f, testing.Flow) * engineMax;
                through = Mathf.Max(0f, testing.AirPerSteam) * steam;
                wet = testing.Wetness;
                // A test's steam between beats is the blower's when it stands.
                blower = testing.Beats > 0.1f ? 0f : 1f;
            }
            else
#endif
            {
                steam = fireNow.StackSteam;
                through = fireNow.AirThrough;
                // The exhaust's water, unchanged while the engine takes no steam.
                wet = float.IsNaN(fireNow.ExhaustWetness) ? wetness : fireNow.ExhaustWetness;
                blower = steam > 0.02f ? Mathf.Clamp01(fireNow.BlowerSteam / steam) : 1f;
            }
            steamFlowNow = steam;
            inputs.ExhaustSteamShare = 1f - blower;
            var flue = steam > 0.02f ? Mathf.Min(MostFlueGas, Mathf.Max(0f, through) / steam) : MostFlueGas;
            var settle = 1f - Mathf.Exp(-dt / SteamSettling);
            flueGas += (flue - flueGas) * settle;
            wetness += (wet - wetness) * settle;
            var air = PlumeWeather.Air;
            steamCloud = SteamCloud.ForBeats(air, tuning.FlueGasMixing * flueGas, wetness, out steamWhite);
            // The stream between beats: the blower's narrow jet meets less of
            // the flue gas, and its steam is dry.
            streamCloud = SteamCloud.For(air, Mathf.Lerp(tuning.FlueGasMixing, tuning.BlowerFlueGasMixing, blower) * flueGas, wetness * (1f - blower));
            waterCloud = SteamCloud.For(air, SteamCloud.FlueGasPerFireWater);
            plugCloud = SteamCloud.For(air, 0f);
            var visibility = StackHost.SteamVisibility;
            inputs.SteamWhiteness = PlumeSettings.ScaleSteamWhiteness(steamWhite, visibility);
            inputs.WaterWhiteness = PlumeSettings.ScaleSteamWhiteness(waterCloud.Whiteness, visibility);
            inputs.BlowerWhiteness = PlumeSettings.ScaleSteamWhiteness(streamCloud.Whiteness, visibility);
            stackFlux = PlumeRise.StackFlux(stackHeat, steam) * tuning.Buoyancy;
        }

        // A beat's exhaust begins: its particles leave over the blowdown and
        // the return stroke (ExhaustBlast), its cinders with its first
        // surge. <paramref name="since"/> s ago, the crank having turned
        // <paramref name="turned"/> revolutions since.
        private void BeginBeat(Puff puff, int engine, float pressure, float since, float turned, Vector3 carVelocity)
        {
            LastPuff = puff;
            beatCount++;
            var share = EmitShare;
            var particles = SmokeDetail.Scaled(puff.Particles, share, ref puffParticlesDue, least: 1);
            var beat = new PendingBeat
            {
                Puff = puff,
                Engine = engine,
                Release = ExhaustBlast.Begin(particles, pressure),
                Particles = particles,
                // The custom effects add streaks for the jet itself, right
                // above the stack.
                Streaks = jet != null ? SmokeDetail.Scaled(Mathf.Max(2, puff.Particles / 2), share, ref jetStreaksDue, least: 1) : 0,
                Soot = SmokeDetail.Scaled(puff.SootParticles, share, ref sootParticlesDue),
            };
            ExhaustBlast.Step(ref beat.Release, since, turned);
            // The oldest gives way when too many wait (a crank stopped mid-stroke).
            if (pendingBeatCount == pendingBeats.Length)
            {
                System.Array.Copy(pendingBeats, 1, pendingBeats, 0, pendingBeatCount - 1);
                pendingBeatCount--;
            }
            pendingBeats[pendingBeatCount++] = beat;
            if (Look.SurgeWave > 0.5f)
            {
                var waveSpeed = Mathf.Lerp(14f, 22f, Mathf.Clamp01(beatHard));
                var waveStrength = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(beatHard));
                var wave = PlumeSurge.Begin(waveSpeed, waveStrength, since, Look.SurgeDecay);
                if (wave.Alive > 0f)
                {
                    if (surgeWaveCount == surgeWaves.Length)
                    {
                        System.Array.Copy(surgeWaves, 1, surgeWaves, 0, surgeWaveCount - 1);
                        surgeWaveCount--;
                    }
                    surgeWaves[surgeWaveCount++] = wave;
                }
            }

            // Usually well under one spark a beat: round at random. A stoker's
            // lost fines go out with the beat too.
            var shook = Mathf.Min(shakeCinders, ShakeCindersPerBeat);
            shakeCinders -= shook;
            // An oil burner throws no cinders.
            var expected = !fireNow.Cinders ? 0f : stackShare * (puff.Sparks + (stokerCinders + shook) * StokerCindersPerKg * tuning.Sparks / DefaultSparkSetting);
            stokerCinders = 0f;
            var sparks = Mathf.FloorToInt(expected) + (Random.value < expected % 1f ? 1 : 0);
            for (var i = 0; i < sparks && embers.Length > 0; i++)
            {
                Emit(embers[i % embers.Length], PlumeModel.SparkLaunchSpeed(puff), Random.Range(SparkMinSize, SparkMaxSize),
                    Color.white, carVelocity, SparkSpread, 0.85f, 1.25f, Random.Range(SparkMinLife, SparkMaxLife));
            }
        }

        // The particles the beats' steam has let out by now, each at the
        // speed of the stack's flow as it left and as far up as it has come
        // since.
        private void ReleaseBeats(Vector3 carVelocity)
        {
            var kept = 0;
            for (var i = 0; i < pendingBeatCount; i++)
            {
                ref var beat = ref pendingBeats[i];
                while (ExhaustBlast.Next(ref beat.Release, out var flow, out var due))
                    EmitBeatParticle(ref beat, flow, due, carVelocity);
                if (beat.Release.Done)
                    continue;
                if (kept != i)
                    pendingBeats[kept] = beat;
                kept++;
            }
            pendingBeatCount = kept;
        }

        private void EmitBeatParticle(ref PendingBeat beat, float flow, float due, Vector3 carVelocity)
        {
            var puff = beat.Puff;
            var color = ToColor(puff.Color);
            var speedFlow = Look.BlastSpeedPower > 0f && Look.BlastSpeedPower != 1f
                ? Mathf.Pow(Mathf.Clamp01(flow), Look.BlastSpeedPower)
                : flow;
            var speed = ExhaustBlast.Speed(speedFlow, puff.Speed, Mathf.Min(LeastBeatSpeed, puff.Speed));
            var late = Mathf.Min(due, Time.deltaTime);
            // As a cluster, a bigger head with lobes beside it; else each
            // the puff's size up the jet.
            var cluster = Mathf.Clamp01(Mathf.Lerp(Look.LightBeatCluster, Look.BeatCluster, Mathf.Clamp01(beatHard)));
            var head = beat.Out == 0;
            var surgeWaveOn = Look.SurgeWave > 0.5f;
            var shearOn = Look.JetShear > 0.5f;
            var isBlowdownCore = flow > 0.35f && (head || beat.Particles < 12 || beat.Out % 4 != 3);
            var isCore = shearOn && isBlowdownCore;
            beat.Out++;
            var maxDisk = 0.60f * boreRadius;
            var surge = Mathf.Clamp01(speedFlow);
            float emitSpeed, emitSize, emitSpread, emitRadial;
            var emitColor = color;
            if (surgeWaveOn && shearOn)
            {
                // Continuous radial distribution across the bore: smooth parabolic
                // pipe-flow launch instead of a binary fast-ball vs slow-fog split.
                var u = head ? Random.Range(0f, 0.25f) : Mathf.Sqrt(Random.value);
                var coreSpeed = Mathf.Lerp(speed, puff.Speed, 0.5f);
                var edgeSpeed = Mathf.Max(LeastBeatSpeed, speed * Mathf.Clamp(Look.RimSpeed, 0.2f, 1f));
                emitSpeed = PlumeSurge.PipeSpeed(u, coreSpeed, edgeSpeed);
                emitSize = puff.Size * Mathf.Lerp(0.95f, ClusterLobe, u);
                emitSpread = Mathf.Lerp(PuffSpread * 0.65f, ClusterSpread * 0.8f, u * u);
                emitRadial = u;
                emitColor.a *= Mathf.Lerp(1f, Mathf.Clamp01(Look.RimOpacity), u * u);
            }
            else if (shearOn)
            {
                if (isCore)
                {
                    // Closely spaced blowdown parcels travel together until the head entrains air.
                    emitSpeed = Mathf.Lerp(speed, puff.Speed, 0.7f);
                    emitSize = puff.Size * (head ? 1f : 0.8f);
                    emitSpread = PuffSpread * 0.6f;
                    emitRadial = Random.Range(0f, 0.15f);
                }
                else
                {
                    emitSpeed = Mathf.Max(LeastBeatSpeed, speed * Mathf.Clamp(Look.RimSpeed, 0.2f, 1f));
                    emitSize = puff.Size * ClusterLobe;
                    emitSpread = Mathf.Lerp(PuffSpread, ClusterSpread, cluster);
                    emitRadial = Random.Range(0.8f, 1f);
                    emitColor.a *= Mathf.Clamp01(Look.RimOpacity);
                }
            }
            else
            {
                emitSpeed = speed;
                emitSize = puff.Size * (head ? Mathf.Lerp(1f, ClusterCore, cluster) : Mathf.Lerp(1f, ClusterLobe, cluster));
                emitSpread = head ? PuffSpread : Mathf.Lerp(PuffSpread, ClusterSpread, cluster);
                emitRadial = 0.5f;
            }
            Emit(smoke, emitSpeed, emitSize, emitColor, carVelocity, emitSpread,
                BeatSpeedSlowest, BeatSpeedFastest, Lifetime(smoke, puff.LifetimeScale),
                Aloft(smoke), puff.SmokeShare, ToColor(puff.SmokeColor), steamCloud, late: late, maxDisk: maxDisk, surge: surge, radial: emitRadial);

            // The jet's streaks: its smoke, and its white only as far as it
            // has formed in their half second.
            if (jet != null)
            {
                var parcel = new JetParcel { Thickness = PlumeRise.Parcel(puff.Color.A, puff.SmokeShare), SmokeColor = ToColor(puff.SmokeColor) };
                for (; beat.StreaksOut * beat.Particles < beat.Out * beat.Streaks; beat.StreaksOut++)
                {
                    var seed = (uint)Random.Range(int.MinValue, int.MaxValue);
                    jetParcels.Expect(seed, parcel);
                    Emit(jet, speed, puff.Size * JetStreakSize, JetColor(parcel, 0f), carVelocity, PuffSpread * 0.5f, 0.85f, 1.1f, seed: seed, late: late);
                }
            }

            // A dark puff's sooty core goes into the cloud's own system, drawn
            // among its particles by distance: in a system of its own it was
            // drawn over the whole cloud, white steam in front of it too, and
            // a fresh charge's black smoke cut through the steam as a layer
            // (ThinBlueWarrior, Nexus, 2026-10-19). It keeps its shorter
            // life, drawn as the Soot system's.
            // As one exhaust it carries the puff's own steam with its smoke,
            // a little denser and its smoke a little darker: all smoke, it
            // stayed dark among puffs that kept their white (2026-11-12).
            if (beat.SootOut * beat.Particles < beat.Out * beat.Soot)
            {
                var one = Look.OneExhaust > 0.5f;
                var soot = new Color(color.r * 0.8f, color.g * 0.8f, color.b * 0.8f, Mathf.Min(1f, color.a + 0.1f));
                var sootSmoke = new Color(puff.SmokeColor.R * 0.8f, puff.SmokeColor.G * 0.8f, puff.SmokeColor.B * 0.8f, 1f);
                var sootSpeed = shearOn ? speed * 1.05f : speed * 0.9f;
                var sootSpread = shearOn ? PuffSpread * 0.6f : PuffSpread;
                for (; beat.SootOut * beat.Particles < beat.Out * beat.Soot; beat.SootOut++)
                {
                    var sootRadial = surgeWaveOn && shearOn ? Random.Range(0f, 0.45f) : (shearOn ? 0f : PlumeAloft.NoShearBand);
                    Emit(smoke, sootSpeed, puff.Size * 0.6f, soot, carVelocity, sootSpread, BeatSpeedSlowest, BeatSpeedFastest,
                        SootLifetime(puff.LifetimeScale), Aloft(smoke), one ? puff.SmokeShare : 1f, one ? sootSmoke : soot, steamCloud,
                        late: late, maxDisk: maxDisk, surge: surge, radial: sootRadial);
                }
            }
        }

        // A jet streak's color <paramref name="age"/> s out of the stack: its
        // smoke, and as much of its white as has formed by then, as the
        // cloud's particles beside it.
        private Color JetColor(JetParcel parcel, float age, float height = 0f)
        {
            var past = MouthAir - stackVelocity;
            var steam = PlumeRise.SteamLeft(parcel.Thickness, steamCloud, age, new Vector2(past.x, past.z).magnitude, tuning.SteamMixing, tuning.SteamForming,
                SteamCloud.Sheath(height, 2f * boreRadius, tuning.WhiteByHeight));
            var whole = steam + parcel.Thickness.SmokeDepth;
            var tint = whole > 1e-4f ? PlumeModel.SmokeTint(parcel.Thickness.SmokeDepth / whole) : 1f;
            var white = PlumeModel.Steam;
            return new Color(Mathf.Lerp(white.R, parcel.SmokeColor.r, tint), Mathf.Lerp(white.G, parcel.SmokeColor.g, tint),
                Mathf.Lerp(white.B, parcel.SmokeColor.b, tint), PlumeRise.OpacityOf(whole, 0f));
        }

        // Sample the emitter disk here so each particle can start at its
        // own depth in the system's simulation space.
        private void Emit(ParticleSystem system, float speed, float size, Color color, Vector3 carVelocity,
            float spread, float slowest, float fastest, float lifetime = 0f, PlumeAloft plume = null, float smokeShare = 0f,
            Color smokeColor = default, SteamCloud cloud = null, uint seed = 0, float late = 0f, float maxDisk = float.PositiveInfinity, float surge = 1f, float radial = PlumeAloft.NoShearBand,
            float streamKeep = 1f)
        {
            var transform = system.transform;
            var up = transform.up;
            var disk = Random.insideUnitCircle * Mathf.Min(system.shape.radius, maxDisk);
            var start = Emitter(system) + transform.right * disk.x + transform.forward * disk.y;
            var jitter = Random.insideUnitSphere * spread;
            var launch = (up + jitter).normalized * (speed * Random.Range(slowest, fastest));
            // Keep the maker's emitter as the geometry reference. Only the
            // mixed exhaust starts deeper, so the mouth, vents, shimmer and
            // cinders stay put. Drift confines everything below the same lip.
            if (system == smoke)
            {
                var axialSpeed = Vector3.Dot(launch, up);
                var recess = Smokebox.Recess(stackLip, boreRadius, axialSpeed);
                if (recess > 0f)
                {
                    start -= up * recess;
                    // Aim through the throat even when the first frame takes
                    // the particle all the way through the chimney.
                    launch = up * axialSpeed;
                    lifetime = (lifetime > 0f ? lifetime : DrawLifetime(system)) + recess / axialSpeed;
                }
            }
            // A system in the stack's own space already moves with it.
            var local = system.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            var lead = local ? Vector3.zero : carVelocity * Time.deltaTime;
            var emit = new ParticleSystem.EmitParams
            {
                // One that left a moment ago (late) has come this far up the stack.
                position = SimulationPoint(system, start - lead + launch * late),
                applyShapeToPosition = false,
                velocity = local
                    ? transform.InverseTransformDirection(launch)
                    : launch + carVelocity,
                startSize = size * Random.Range(0.8f, 1.2f),
                startColor = color,
            };
            if (lifetime > 0f)
                emit.startLifetime = lifetime;
            if (seed != 0)
                emit.randomSeed = seed;
            if (plume != null)
            {
                // The plume knows the particle by its seed: how much is smoke.
                emit.randomSeed = (uint)Random.Range(int.MinValue, int.MaxValue);
                plume.Expect(emit.randomSeed, color, emit.startSize, smokeShare, smokeShare > 0f ? smokeColor : color, cloud, surge, radial, streamKeep,
                    UnmixedPlace(transform, disk, system.shape.radius, emit.randomSeed));
            }
            system.Emit(emit, 1);
        }

        // #189: the air past the stack and how far its exhaust leaves
        // unmixed (PlumeModel.UnmixGate) this frame, set by the plume before
        // it emits.
        private static Vector3 unmixPast;
        private static float unmixGate;

        // #189: how much more smoke than steam a particle leaving at
        // <paramref name="disk"/> across the lip carries, -1 to 1, about zero
        // over a beat: the core and the downwind side smokier, the rim and
        // the windward side steamier, and chance; split toward one or the
        // other (the square root), so the two show side by side rather than
        // as one grey. 0 unless a smoky fire is worked hard.
        private static float UnmixedPlace(Transform stack, Vector2 disk, float radius, uint seed)
        {
            if (!(unmixGate > 1e-3f) || !(radius > 1e-4f))
                return 0f;
            var r = disk / radius;
            var core = 1f - 2f * Mathf.Min(1f, r.sqrMagnitude);
            var past = new Vector2(Vector3.Dot(unmixPast, stack.right), Vector3.Dot(unmixPast, stack.forward));
            var side = past.sqrMagnitude > 0.09f ? Vector2.Dot(r, past.normalized) : 0f;
            var chance = PlumeParcels.SootVariation(seed ^ 0x5bd1e995u);
            var m = Mathf.Clamp(Look.UnmixCore * core + Look.UnmixSide * side + Look.UnmixRandom * chance, -1f, 1f);
            return unmixGate * Mathf.Sign(m) * Mathf.Sqrt(Mathf.Abs(m));
        }

        private static Color ToColor(PlumeColor c) => new Color(c.R, c.G, c.B, c.A);

        // A particle's lifetime drawn as the system draws it, scaled; 0 (the
        // system's own) when unscaled.
        private static float Lifetime(ParticleSystem system, float scale)
        {
            if (!(scale > 1.001f))
                return 0f;
            return DrawLifetime(system) * scale;
        }

        // The sooty core's life: the Soot system's, 4 to 7 s against the
        // cloud's 6 to 10, or seven tenths of the cloud's in a bundle without it.
        private float SootLifetime(float scale) =>
            (sootCore != null ? DrawLifetime(sootCore) : 0.7f * DrawLifetime(smoke)) * Mathf.Max(1f, scale);

        private static float DrawLifetime(ParticleSystem system)
        {
            var curve = system.main.startLifetime;
            var life = curve.mode == ParticleSystemCurveMode.TwoConstants
                ? Random.Range(curve.constantMin, curve.constantMax)
                : curve.mode == ParticleSystemCurveMode.Constant ? curve.constant : curve.Evaluate(Random.value);
            return life;
        }
    }
}
