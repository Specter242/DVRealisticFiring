using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
    internal sealed partial class ChimneyPlume
    {
        // The opaque chimney wall sits ~1.26x boreRadius (capped by outsideRadius
        // so stray adjacent meshes on the S060 can't inflate it). Clamping the
        // shader's 0.79 puff edge (DrawnEdge = 0.80) against that true barrel
        // wall BOTH below and above the lip lets the dense puff core (~0.59)
        // fill the full bore inside the bowl while ensuring no sprite ever
        // hangs below the lip outside the barrel wall.
        private const float DrawnEdge = 0.80f;

        private float BarrelRadius => Mathf.Min(outsideRadius, boreRadius * 1.26f);

        private float Widest(float height, float horiz)
        {
            var barrel = BarrelRadius;
            var wall = Mathf.Max(0f, barrel - horiz);
            var reach = height <= 0f
                ? Mathf.Max(0.25f * boreRadius, wall)
                : Mathf.Sqrt(wall * wall + height * height);
            var clearBack = Mathf.InverseLerp(barrel + 1.5f, barrel + 4.5f, horiz);
            if (clearBack > 0f)
                reach = Mathf.Lerp(reach, Mathf.Sqrt(barrel * barrel + horiz * horiz + height * height), clearBack);
            return 2f * reach / DrawnEdge;
        }

        private const float NeckReach = 10f;
        private const float FarSpread = 0.5f * PlumeRise.WidthPerHeight;

        // A beat <paramref name="hard"/> (0 to 1, PlumeModel.BeatStrength)
        // leaves and spreads from a light beat's width and rate to a hard one's;
        // between beats while working (surge = 0), the column keeps its bore
        // width at the lip (no pinching off) while spreading less above it so
        // each beat visibly pulses outward as it shoots up. With JetShear on,
        // fast center-core puffs stay tighter and outer rim puffs stay lobe-sized
        // in the near-stack shear layer so the fast core shoots visibly up the
        // middle while slower billows roll on the edges.
        private float Least(float above, float hard, float surge, float radial)
        {
            var h = Mathf.Clamp01(hard);
            var spreadScale = Mathf.Lerp(Mathf.Clamp01(Look.StreamWidth), 1f, Mathf.Clamp01(surge));
            var jetZone = PlumeAloft.Air.ShearWeight(above, radial);
            var shear = Mathf.Clamp01(Look.JetShear) * jetZone;
            var radialScale = Mathf.Lerp(1f, Mathf.Lerp(Mathf.Clamp(Look.CoreWidth, 0.2f, 1f), Mathf.Clamp(Look.RimWidth, 0.2f, 1f), Mathf.Clamp01(radial)), shear);
            return Spreading(above,
                Mathf.Lerp(Look.LightLipWidth, Look.LipWidth, h),
                Mathf.Lerp(Look.LightSpread, Look.NeckSpread, h) * spreadScale * radialScale);
        }

        // The width, drawn, of what leaves the lip <paramref name="lip"/> ×
        // the bore wide and spreads as the exhaust does <paramref name="above"/>
        // m over it, at <paramref name="spread"/> m of radius a metre past the neck.
        private float Spreading(float above, float lip, float spread)
        {
            var mouthRadius = BarrelRadius;
            var neck = Look.Neck * 2f * mouthRadius;
            var near = Mathf.Clamp(above - neck, 0f, NeckReach);
            var far = Mathf.Max(0f, above - neck - NeckReach);
            return (lip * 2f * mouthRadius + 2f * spread * near + 2f * FarSpread * far) / VisibleShare;
        }

        // Cinders are heavy for their size: light drag toward still air and
        // full gravity, so they arc up and fall back (PlumeModel.SparkDrag).
        private void Fly(ParticleSystem system, float dt)
        {
            if (system == null)
                return;
            var count = Particles(system);
            if (count == 0)
                return;
            var keep = Mathf.Exp(-PlumeModel.SparkDrag * dt);
            var fall = Vector3.down * (PlumeModel.Gravity * dt);
            var local = system.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            var wind = local
                ? system.transform.InverseTransformDirection(airVelocity - stackVelocity)
                : airVelocity;
            // In a tunnel none of the weather's wind, where the roof's samples
            // are in this system's space each cinder by its own place.
            var weather = local ? system.transform.InverseTransformDirection(PlumeWeather.Wind) : PlumeWeather.Wind;
            var bySpot = SameSpace(system, smoke);
            var open = wind;
            var up = local ? system.transform.InverseTransformDirection(Vector3.up) : Vector3.up;
            var hasCap = RoofLevel(system, up, out var cap);
            for (var i = 0; i < count; i++)
            {
                wind = open - weather * (bySpot ? roof.InBore(buffer[i].position) ? 1f : 0f : mouthShelter);
                var velocity = wind + (buffer[i].velocity - wind) * keep + fall;
                // A cinder that strikes a tunnel's roof falls back off it.
                var level = Vector3.Dot(buffer[i].position, up);
                var upward = Vector3.Dot(velocity, up);
                if (hasCap && level > cap)
                {
                    buffer[i].position += up * (cap - level);
                    if (upward > 0f)
                        velocity -= up * ((1f + CinderBounce) * upward);
                }
                buffer[i].velocity = velocity;
            }
            UploadParticles(system, count);
        }

        // In the narrow-jet zone: below its top along the stack's axis, and
        // near the axis. By height alone, smoke the train had left behind
        // below the stack's level (past a crest, or where the line falls
        // away) was taken back into the zone: carried along with the train
        // and never retired until it rose back above the stack (loady740,
        // Nexus, 2026-10-27: a line of puffs left in the air).
        private static bool InZone(Vector3 position, Vector3 emitter, Vector3 axis, float zone)
        {
            var offset = position - emitter;
            var along = Vector3.Dot(offset, axis);
            return along < zone && (offset - axis * along).sqrMagnitude < ZoneReach * ZoneReach;
        }

        private int Particles(ParticleSystem system)
        {
            using var timing = StackHost.TimePhase(PlumePhase.Buffers);
            var capacity = system.main.maxParticles;
            if (buffer.Length < capacity)
                buffer = new ParticleSystem.Particle[capacity];
            return system.GetParticles(buffer);
        }

        private void UploadParticles(ParticleSystem system, int count)
        {
            using var timing = StackHost.TimePhase(PlumePhase.Buffers);
            system.SetParticles(buffer, count);
        }

        // In the narrow-jet zone a particle is held thin and carried with the
        // stack: each frame it takes the stack's current velocity plus its own
        // rise, so speeding up, braking, or curving cannot push it through the
        // stack's wall. Above the zone: linear drag toward still air plus the
        // plume's rise at its height (PlumeRise), so a puff stops after its
        // launch speed over the drag (the jet length for the hardest beat)
        // and then rises with the plume; the stack's velocity it carried
        // decays the same way, so the plume trails behind a moving train. The
        // cloud and sooty core are carried as the plume (PlumeAloft): wide,
        // fading, and fewer as they rise. A system in the stack's own space
        // (the jet) moves with the stack already, and the still air there
        // blows back at the train's speed.
        private void Drift(ParticleSystem system, float dt, bool lift)
        {
            // An empty system (the unused soot core) costs no copy.
            if (system == null || system.particleCount == 0)
                return;
            var count = Particles(system);
            if (count == 0)
                return;

            var keep = Mathf.Exp(-PlumeModel.JetDrag(tuning) * dt);
            var space = system.transform;
            var local = system.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            var up = local ? space.InverseTransformDirection(Vector3.up) : Vector3.up;
            var flux = lift ? stackFlux : 0f;
            // The air the smoke drifts in: the weather's wind (and a test's
            // train speed); past the stack, the wind less the train's own speed.
            var wind = airVelocity;
            var past = wind - stackVelocity;
            var airSpeed = new Vector2(past.x, past.z).magnitude;
            var sun = Sun();
            var toSun = sun != null && sun.isActiveAndEnabled ? -sun.transform.forward : Vector3.zero;
            // Where the plume is seen from, for its silhouette (a capture's held view first).
            var eyeCamera = PlayerManager.ActiveCamera;
#if PUBLIC_RELEASE
            var eye = eyeCamera != null ? eyeCamera.transform.position : (Vector3?)null;
#else
            var eye = PlumeCapture.HeldAt ?? (eyeCamera != null ? eyeCamera.transform.position : (Vector3?)null);
#endif
            // Built-in distance fog alone misses the game's local valley fog.
            var fog = eye.HasValue ? PlumeWeather.Fog : 0f;
            var axis = local ? Vector3.up : space.up;
            var carried = local ? Vector3.zero : stackVelocity;
            var air = local ? space.InverseTransformDirection(past) : wind;
            var worldWind = PlumeWeather.Wind;
            var simWind = local ? space.InverseTransformDirection(worldWind) : worldWind;
            var zone = stackLip.HasValue
                ? Mathf.Min(Mathf.Max(0f, stackLip.Value) + LipMargin, Look.JetZone)
                : Look.JetZone;
            var emitter = SimulationPoint(system, Emitter(system));
            var zoneTop = emitter + axis * zone;
            if (aloft.TryGetValue(system, out var plume))
            {
                var ageScale = 1f;
                if (puffMaterials.TryGetValue(system, out var puffMaterial) && puffMaterial != null && puffMaterial.HasProperty(PuffAgeScaleId))
                {
                    ageScale = AsParcels
                        ? 1f
                        : PlumeRise.PuffAgeScale(wispTrainSpeed, plume.PlayingTime, Mathf.Max(Look.WispAgeTo, Look.ThinWispAgeTo), Look.PuffTrail);
                    puffMaterial.SetFloat(PuffAgeScaleId, ageScale);
                    if (system == smoke)
                        lastPuffAgeScale = ageScale;
                }
                Carry(system, plume, count, new PlumeAloft.Air
                {
                    Up = up,
                    Still = air,
                    Drag = PlumeModel.JetDrag(tuning),
                    Elapsed = dt,
                    Period = passPeriod,
                    Flux = flux,
                    Speed = airSpeed,
                    Train = carried,
                    Wind = simWind,
                    InversionCeiling = PlumeWeather.InversionCeiling,
                    InversionStrength = PlumeWeather.InversionStrength,
                    TrainSpeed = wispTrainSpeed,
                    ExitSpeed = exitSpeed,
                    Cloud = steamCloud,
                    Mixing = tuning.SteamMixing,
                    Forming = tuning.SteamForming,
                    WakeCarry = tuning.WakeCarry,
                    WakeDepth = tuning.WakeDepth,
                    JetWidth = Look.JetWidth,
                    Fray = Look.Fray,
                    Eddies = Look.Eddies,
                    LocalGusts = Look.LocalGusts,
                    IdleWisps = Look.IdleWisps,
                    RiseShown = Look.RiseShown,
                    NearRise = Look.NearRise,
                    JetShear = Look.JetShear,
                    CoreDrag = Look.CoreDrag,
                    RimDrag = Look.RimDrag,
                    RimPeel = Look.RimPeel,
                    RimVeil = Look.RimVeil,
                    SurgeWave = Look.SurgeWave,
                    SurgeBoost = Look.SurgeBoost,
                    SurgeBulge = Look.SurgeBulge,
                    SurgeFocus = Look.SurgeFocus,
                    SurgeRoll = Look.SurgeRoll,
                    UnmixTime = Look.UnmixTime,
                    Waves = surgeWaves,
                    WaveCount = surgeWaveCount,
                    Spread = tuning.TrailSpread,
                    FillWidth = Look.FillWidth,
                    SmokeFillWidth = Look.SmokeFillWidth,
                    Disperse = Look.Disperse,
                    Overlap = Look.Overlap,
                    SmokeAsSteamFrom = Look.SmokeAsSteamFrom,
                    WispLargestFrom = Look.WispLargestFrom,
                    WispLargestTo = Look.WispLargestTo,
                    WispShare = Look.WispShare,
                    WispAgeFrom = WispAgeFrom * ageScale,
                    WispAgeTo = WispAgeTo * ageScale,
                    WispFrayEdge = Look.WispFrayEdge,
                    WispBelow = Look.WispBelow,
                    WispAbove = Look.WispAbove,
                    ShapeAcross = Look.ShapeAcross > 0.5f,
                    ShapeSmoothing = Look.ShapeSmoothing,
                    SmokeAsSteamTo = Look.SmokeAsSteamTo,
                    Shape = Look.PlumeShape > 0f,
                    ToSun = local ? space.InverseTransformDirection(toSun) : toSun,
                    HasEye = eye.HasValue,
                    Eye = eye.HasValue ? SimulationPoint(system, eye.Value) : Vector3.zero,
                    Fog = fog,
                    ShadowDensity = Look.SunShadow > 0f ? Look.ShadowDensity : 0f,
                    BillowAge = Look.BillowAge,
                    Puffs = rollingPuffs,
                    PuffFamilies = rollingFamilies,
                    Churn = Look.Churn,
                    ChurnFrom = Look.ChurnFrom,
                    ChurnTo = Look.ChurnTo,
                    ChurnSize = Look.ChurnSize,
                    RollRate = Look.RollRate,
                    RollSlows = Look.RollSlows,
                    Roof = SameSpace(system, smoke) ? roof : null,
                    InTunnel = roof.OverStack is TunnelRoof.Sample bore && !bore.Hall,
                    Shelter = mouthShelter,
                    Faint = SmokeDetail.Faint(StackHost.Quality),
                    Floor = Vector3.Dot(zoneTop, up),
                    Parcels = Look.Parcels,
                    Bore = 2f * boreRadius,
                    BeatHard = beatHard,
                    BlastSpread = Look.ParcelBlast,
                    Roll = Look.ParcelRoll,
                    MixedBelow = Look.ParcelMixedBelow,
                    MixedAbove = Look.ParcelMixedAbove,
                    JetLength = tuning.JetLength,
                    Neck = Look.Neck * 2f * boreRadius,
                    WhiteByHeight = tuning.WhiteByHeight,
                    Lump = Look.ParcelLump,
                    LeastLump = Look.ParcelLeast,
                    LumpsAcross = Look.ParcelsAcross,
                    ParcelArea = Look.ParcelArea,
                    LightSmoke = Look.ParcelLightSmoke,
                    DenseSmoke = Look.ParcelDenseSmoke,
                    StreamRetireFrom = Look.StreamRetireFrom,
                    StreamRetireOver = Look.StreamRetireOver,
                }, emitter, axis, zone, zoneTop, carried);
                return;
            }
            // Not the plume aloft (the jet, the hot gas): the air at the mouth.
            past = MouthAir - stackVelocity;
            airSpeed = new Vector2(past.x, past.z).magnitude;
            air = local ? space.InverseTransformDirection(past) : MouthAir;
            var hasCap = RoofLevel(system, up, out var cap);
            var growth = system.sizeOverLifetime.enabled ? system.sizeOverLifetime.size : new ParticleSystem.MinMaxCurve(1f);
            if (!intendedSizes.TryGetValue(system, out var sizes))
                intendedSizes[system] = sizes = new SeedMemory<float>();
            var streaks = system == jet && jetVelocityScale > 0f;
            var jetTransmission = system == jet && fog > 0f
                ? PlumeClimate.SmokeTransmission(fog, (eye.Value - space.position).sqrMagnitude)
                : 1f;
            for (var i = 0; i < count; i++)
            {
                var particle = buffer[i];
                var intended = sizes.Recall(particle.randomSeed, particle.startSize);
                var life = particle.startLifetime > 0f ? 1f - particle.remainingLifetime / particle.startLifetime : 0f;
                var shown = intended * growth.Evaluate(life);
                var velocity = streaks ? jetVelocities.Recall(particle.randomSeed, particle.velocity) : particle.velocity;
                var inZone = InZone(particle.position, emitter, axis, zone);
                float drawn;
                var offset = particle.position - zoneTop;
                if (inZone)
                {
                    var along = Vector3.Dot(offset, axis);
                    var horiz = (offset - axis * along).magnitude;
                    drawn = Mathf.Min(shown, Widest(along, horiz));
                    var upward = Mathf.Max(Vector3.Dot(velocity - carried, axis), MinZoneRise);
                    velocity = carried + axis * upward;
                }
                else
                {
                    var height = Vector3.Dot(offset, up);
                    var horiz = (offset - up * height).magnitude;
                    drawn = Mathf.Min(system == heat ? Mathf.Max(shown, HotWidth(particle, zoneTop, up, airSpeed)) : shown,
                        Widest(height, horiz));
                    var rise = PlumeRise.RiseSpeed(flux, height, airSpeed);
                    var target = air + up * rise;
                    velocity = target + (velocity - target) * keep;
                    // A tunnel's roof stops it.
                    var level = Vector3.Dot(particle.position, up);
                    if (hasCap && level > cap)
                        particle.position += up * (cap - level);
                    var upward = Vector3.Dot(velocity, up);
                    if (hasCap && level >= cap - RoofBand && upward > 0f)
                        velocity -= up * upward;
                }
                particle.startSize = shown > 1e-4f ? intended * drawn / shown : intended;

                if (system == heat)
                {
                    var strength = heatStrengths.Recall(particle.randomSeed, ((Color)particle.startColor).a);
                    var born = Mathf.Max(1e-3f, intended * growth.Evaluate(0f));
                    var diffused = strength * Mathf.Pow(Mathf.Min(1f, born / Mathf.Max(born, drawn)), Look.ShimmerDiffuse);
                    particle.startColor = new Color(1f, 1f, 1f, diffused);
                }

                if (system == jet && jetParcels.TryRecall(particle.randomSeed, out var jetParcel))
                {
                    var age = Mathf.Max(0f, particle.startLifetime - particle.remainingLifetime);
                    var jetColor = JetColor(jetParcel, age, Vector3.Dot(particle.position - zoneTop, up));
                    jetColor.a *= jetTransmission;
                    particle.startColor = jetColor;
                }

                if (streaks)
                {
                    // Inside the stack a streak runs straight down it. Above,
                    // it points back at the mouth, and the particle is moved
                    // by the difference so it still travels by its true velocity.
                    var drawnVelocity = velocity;
                    if (!inZone)
                    {
                        var toMouth = particle.position - zoneTop;
                        var room = Mathf.Max(0f, toMouth.magnitude - jetLengthScale * drawn);
                        var length = Mathf.Min(jetVelocityScale * velocity.magnitude, room);
                        drawnVelocity = toMouth.normalized * (length / jetVelocityScale);
                    }
                    particle.position += (velocity - drawnVelocity) * dt;
                    particle.velocity = drawnVelocity;
                    jetVelocities.Keep(particle.randomSeed, velocity);
                }
                else
                {
                    particle.velocity = velocity;
                }
                buffer[i] = particle;
            }
            sizes.Forget();
            if (streaks)
                jetVelocities.Forget();
            if (system == jet)
                jetParcels.Forget();
            if (system == heat)
                heatStrengths.Forget();
            UploadParticles(system, count);
        }

        // The width the hot gas has spread to at a shimmer particle: the lip's
        // (× the shimmer's width) spreading as the exhaust does with its
        // height, and by its age's turbulence, as the smoke's plume.
        private float HotWidth(ParticleSystem.Particle particle, Vector3 zoneTop, Vector3 up, float airSpeed)
        {
            var height = Mathf.Max(0f, Vector3.Dot(particle.position - zoneTop, up));
            var age = Mathf.Max(0f, particle.startLifetime - particle.remainingLifetime);
            var plume = PlumeRise.PlumeWidth(height, PlumeRise.SpreadWidth(age, airSpeed, tuning.TrailSpread)) * HotPlumeShare;
            return Look.ShimmerSize * Mathf.Max(Spreading(height, 1f, Look.NeckSpread), plume / VisibleShare);
        }

        // The hot core's share of the plume's visible width.
        private const float HotPlumeShare = 0.5f;

        // The cloud's and sooty core's particles: held thin in the narrow-jet
        // zone and moved with the stack as Drift does there; above it carried
        // as the plume.
        // Reusable scratch arrays for parallel Carry (zero per-frame allocations).
        private PlumeAloft.Record[] workRecords = new PlumeAloft.Record[0];
        private Vector3[] workDrawnPos = new Vector3[0];
        private float[] workAge = new float[0];
        private int[] workDueIndices = new int[0];
        private bool[] workInZone = new bool[0];
        private readonly PlumeAloft.Stats[] parallelChunkStats = new PlumeAloft.Stats[8];
        private readonly float[] parallelChunkTops = new float[8];
        private readonly Vector3[] customChunkMin = new Vector3[8];
        private readonly Vector3[] customChunkMax = new Vector3[8];
        private readonly float[] customChunkRad = new float[8];

        private void Carry(ParticleSystem system, PlumeAloft plume, int count, PlumeAloft.Air air,
            Vector3 emitter, Vector3 axis, float zone, Vector3 zoneTop, Vector3 carried)
        {
            var compact = Look.StableParticleData > 0.5f;
            var kept = 0;
            if (count > SmokeCounts)
                StackHost.SmokeInTheAir();
            var step = Time.deltaTime;
            using (StackHost.TimePhase(PlumePhase.Carry))
            {
                plume.Begin(air, count);
                if (count >= 128 && plume.CanParallelWork)
                {
                    if (workRecords.Length < count)
                    {
                        var cap = Mathf.NextPowerOfTwo(count);
                        workRecords = new PlumeAloft.Record[cap];
                        workDrawnPos = new Vector3[cap];
                        workAge = new float[cap];
                        workDueIndices = new int[cap];
                        workInZone = new bool[cap];
                    }
                    // Fast serial pre-pass: resolve records, enforce inZone velocity, accumulate age-band middles, compact due indices
                    var dueCount = 0;
                    for (var i = 0; i < count; i++)
                    {
                        ref var particle = ref buffer[i];
                        var drawnPos = particle.position + particle.velocity * step;
                        var inZone = InZone(drawnPos, emitter, axis, zone);
                        if (inZone)
                        {
                            var upward = Mathf.Max(Vector3.Dot(particle.velocity - carried, axis), MinZoneRise);
                            particle.velocity = carried + axis * upward;
                            drawnPos = particle.position + particle.velocity * step;
                        }
                        var due = plume.Turn(ref particle, inZone, i);
                        workRecords[i] = plume.Last;
                        if (due)
                        {
                            workDueIndices[dueCount++] = i;
                            workInZone[i] = inZone;
                            workDrawnPos[i] = drawnPos;
                            workAge[i] = Mathf.Max(0f, particle.startLifetime - particle.remainingLifetime);
                        }
                    }
                    // Coarse-chunked parallel Work across CPU cores over ONLY due particles (zero per-frame alloc)
                    if (dueCount >= 256)
                    {
                        var workers = Math.Max(2, Math.Min(4, Environment.ProcessorCount));
                        var chunkSize = Math.Max(48, (dueCount + workers - 1) / workers);
                        var chunks = (dueCount + chunkSize - 1) / chunkSize;
                        var hardFallback = beatHard;
                        Parallel.For(0, chunks, c =>
                        {
                            var start = c * chunkSize;
                            var end = Math.Min(dueCount, start + chunkSize);
                            var ls = default(PlumeAloft.Stats);
                            var lt = 0f;
                            for (var d = start; d < end; d++)
                            {
                                var i = workDueIndices[d];
                                ref var particle = ref buffer[i];
                                var rec = workRecords[i];
                                var inZone = workInZone[i];
                                var offset = workDrawnPos[i] - zoneTop;
                                var height = Vector3.Dot(offset, air.Up);
                                var along = Vector3.Dot(offset, axis);
                                var horiz = (offset - axis * along).magnitude;
                                var above = inZone ? along : offset.magnitude;
                                plume.WorkDirect(ref particle, rec, workAge[i], height,
                                    Least(inZone ? along : Mathf.Max(0f, height), plume.HardOf(rec, hardFallback), rec.Parcel.Surge, rec.Parcel.Radial),
                                    Widest(inZone ? along : height, horiz), inZone, above, ref ls, ref lt, parallel: true);
                                if (!inZone && height < 2f)
                                {
                                    var nextOffset = particle.position + particle.velocity * step - zoneTop;
                                    var nextHeight = Vector3.Dot(nextOffset, air.Up);
                                    var nextAlong = Vector3.Dot(nextOffset, axis);
                                    var nextHoriz = (nextOffset - axis * nextAlong).magnitude;
                                    var nextWidest = Widest(nextHeight, nextHoriz);
                                    if (particle.startSize > nextWidest)
                                        particle.startSize = nextWidest;
                                }
                            }
                            parallelChunkStats[c] = ls;
                            parallelChunkTops[c] = lt;
                        });
                        for (var c = 0; c < chunks; c++)
                            plume.MergeParallelStats(parallelChunkStats[c], parallelChunkTops[c]);
                    }
                    else if (dueCount > 0)
                    {
                        var ls = default(PlumeAloft.Stats);
                        var lt = 0f;
                        var hardFallback = beatHard;
                        for (var d = 0; d < dueCount; d++)
                        {
                            var i = workDueIndices[d];
                            ref var particle = ref buffer[i];
                            var rec = workRecords[i];
                            var inZone = workInZone[i];
                            var offset = workDrawnPos[i] - zoneTop;
                            var height = Vector3.Dot(offset, air.Up);
                            var along = Vector3.Dot(offset, axis);
                            var horiz = (offset - axis * along).magnitude;
                            var above = inZone ? along : offset.magnitude;
                            plume.WorkDirect(ref particle, rec, workAge[i], height,
                                Least(inZone ? along : Mathf.Max(0f, height), plume.HardOf(rec, hardFallback), rec.Parcel.Surge, rec.Parcel.Radial),
                                Widest(inZone ? along : height, horiz), inZone, above, ref ls, ref lt, parallel: false);
                            if (!inZone && height < 2f)
                            {
                                var nextOffset = particle.position + particle.velocity * step - zoneTop;
                                var nextHeight = Vector3.Dot(nextOffset, air.Up);
                                var nextAlong = Vector3.Dot(nextOffset, axis);
                                var nextHoriz = (nextOffset - axis * nextAlong).magnitude;
                                var nextWidest = Widest(nextHeight, nextHoriz);
                                if (particle.startSize > nextWidest)
                                    particle.startSize = nextWidest;
                            }
                        }
                        plume.MergeParallelStats(ls, lt);
                    }
                    // Fast serial compaction
                    for (var i = 0; i < count; i++)
                    {
                        ref var particle = ref buffer[i];
                        if (compact && particle.remainingLifetime <= 0f)
                            continue;
                        plume.SetPlaced(kept, workRecords[i]);
                        if (kept != i)
                            buffer[kept] = particle;
                        kept++;
                    }
                }
                else
                {
                    for (var i = 0; i < count; i++)
                    {
                        // In its place in the buffer: copied out and back, 132
                        // bytes each way for every particle every pass.
                        ref var particle = ref buffer[i];
                        var drawnPos = particle.position + particle.velocity * step;
                        var inZone = InZone(drawnPos, emitter, axis, zone);
                        if (inZone)
                        {
                            var upward = Mathf.Max(Vector3.Dot(particle.velocity - carried, axis), MinZoneRise);
                            particle.velocity = carried + axis * upward;
                            drawnPos = particle.position + particle.velocity * step;
                        }
                        if (plume.Turn(ref particle, inZone, i))
                        {
                            var offset = drawnPos - zoneTop;
                            var height = Vector3.Dot(offset, air.Up);
                            var along = Vector3.Dot(offset, axis);
                            var horiz = (offset - axis * along).magnitude;
                            var above = inZone ? along : offset.magnitude;
                            plume.Work(ref particle, height, Least(inZone ? along : Mathf.Max(0f, height), plume.HardOf(plume.Last, beatHard), plume.Last.Parcel.Surge, plume.Last.Parcel.Radial), Widest(inZone ? along : height, horiz), inZone, above);
                            if (!inZone && height < 2f)
                            {
                                var nextOffset = particle.position + particle.velocity * step - zoneTop;
                                var nextHeight = Vector3.Dot(nextOffset, air.Up);
                                var nextAlong = Vector3.Dot(nextOffset, axis);
                                var nextHoriz = (nextOffset - axis * nextAlong).magnitude;
                                var nextWidest = Widest(nextHeight, nextHoriz);
                                if (particle.startSize > nextWidest)
                                    particle.startSize = nextWidest;
                            }
                        }
                        if (compact && particle.remainingLifetime <= 0f)
                            continue;
                        plume.Keep(kept);
                        if (kept != i)
                            buffer[kept] = particle;
                        kept++;
                    }
                }
                count = kept;
                plume.End();
            }
            plumeTop = Mathf.Max(plumeTop, plume.Top);
            UploadParticles(system, count);
            var targetShape = system == sootCore ? sootShapeData : shapeData;
            var targetExtra = system == sootCore ? sootExtraData : extraData;
            var tiled = PlumeTileRenderer.Active;
            using (StackHost.TimePhase(PlumePhase.CustomData))
            {
                if (compact || tiled)
                {
                    Size(targetShape, count);
                    Size(targetExtra, count);
                }
                else
                {
                    system.GetCustomParticleData(targetShape, ParticleSystemCustomData.Custom1);
                    system.GetCustomParticleData(targetExtra, ParticleSystemCustomData.Custom2);
                }
                var wisps = rollingPuffs > 0;
                var longFrom = Mathf.Min(Look.LongPuffsFrom, Look.LongPuffsBy - 0.01f);
                var invLongSpan = 1f / (Look.LongPuffsBy - longFrom);
                var wispSpin = Look.WispSpin;
                var wispSpinEase = Look.WispSpinEase;
                var filled = Mathf.Min(count, Mathf.Min(targetShape.Count, targetExtra.Count));
                var minB = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var maxB = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                var maxRad = 0f;
                var trackBounds = tiled && system == smoke;
                if (filled >= 2048)
                {
                    var workers = Math.Max(2, Math.Min(4, Environment.ProcessorCount));
                    var chunkSize = Math.Max(128, (filled + workers - 1) / workers);
                    var chunks = (filled + chunkSize - 1) / chunkSize;
                    var hardFallback = beatHard;
                    Parallel.For(0, chunks, c =>
                    {
                        var start = c * chunkSize;
                        var end = Math.Min(filled, start + chunkSize);
                        var lMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                        var lMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                        var lRad = 0f;
                        for (var i = start; i < end; i++)
                        {
                            var record = plume.At(i);
                            var age = buffer[i].startLifetime - buffer[i].remainingLifetime;
                            if (wisps)
                            {
                                var hard = Mathf.SmoothStep(0f, 1f, (plume.HardOf(record, hardFallback) - longFrom) * invLongSpan);
                                targetShape[i] = plume.WispOf(record, age, wispSpin, wispSpinEase, hard);
                            }
                            else if (air.Shape)
                            {
                                targetShape[i] = record.Shape;
                            }
                            targetExtra[i] = plume.ExtraOf(record, age, buffer[i].position);
                            if (trackBounds)
                            {
                                var p = buffer[i].position;
                                if (p.x < lMin.x) lMin.x = p.x;
                                if (p.y < lMin.y) lMin.y = p.y;
                                if (p.z < lMin.z) lMin.z = p.z;
                                if (p.x > lMax.x) lMax.x = p.x;
                                if (p.y > lMax.y) lMax.y = p.y;
                                if (p.z > lMax.z) lMax.z = p.z;
                                var sz = buffer[i].startSize;
                                if (sz > lRad) lRad = sz;
                            }
                        }
                        if (trackBounds)
                        {
                            customChunkMin[c] = lMin;
                            customChunkMax[c] = lMax;
                            customChunkRad[c] = lRad;
                        }
                    });
                    if (trackBounds)
                    {
                        for (var c = 0; c < chunks; c++)
                        {
                            minB = Vector3.Min(minB, customChunkMin[c]);
                            maxB = Vector3.Max(maxB, customChunkMax[c]);
                            if (customChunkRad[c] > maxRad) maxRad = customChunkRad[c];
                        }
                    }
                }
                else
                {
                    for (var i = 0; i < filled; i++)
                    {
                        var record = plume.At(i);
                        var age = buffer[i].startLifetime - buffer[i].remainingLifetime;
                        if (wisps)
                        {
                            var hard = Mathf.SmoothStep(0f, 1f, (plume.HardOf(record, beatHard) - longFrom) * invLongSpan);
                            targetShape[i] = plume.WispOf(record, age, wispSpin, wispSpinEase, hard);
                        }
                        else if (air.Shape)
                        {
                            targetShape[i] = record.Shape;
                        }
                        targetExtra[i] = plume.ExtraOf(record, age, buffer[i].position);
                        if (trackBounds)
                        {
                            var p = buffer[i].position;
                            if (p.x < minB.x) minB.x = p.x;
                            if (p.y < minB.y) minB.y = p.y;
                            if (p.z < minB.z) minB.z = p.z;
                            if (p.x > maxB.x) maxB.x = p.x;
                            if (p.y > maxB.y) maxB.y = p.y;
                            if (p.z > maxB.z) maxB.z = p.z;
                            var sz = buffer[i].startSize;
                            if (sz > maxRad) maxRad = sz;
                        }
                    }
                }
                if (tiled && system == smoke)
                {
                    if (filled > 0)
                    {
                        var pad = Vector3.one * (maxRad * Mathf.Max(1f, Look.Grow) * 0.5f);
                        var wMin = WorldPoint(system, minB) - pad;
                        var wMax = WorldPoint(system, maxB) + pad;
                        tileBounds = new Bounds((wMin + wMax) * 0.5f, wMax - wMin);
                        hasTileBounds = true;
                    }
                    else
                        hasTileBounds = false;
                }
                if (!tiled)
                {
                    if (wisps || air.Shape)
                        system.SetCustomParticleData(targetShape, ParticleSystemCustomData.Custom1);
                    system.SetCustomParticleData(targetExtra, ParticleSystemCustomData.Custom2);
                }
            }
            volume?.Gather(system, buffer, count);
        }

        // A list of <paramref name="count"/> values, whatever it held.
        private static void Size(List<Vector4> list, int count)
        {
            if (list.Count > count)
                list.RemoveRange(count, list.Count - count);
            while (list.Count < count)
                list.Add(default);
        }

        private PlumeAloft Aloft(ParticleSystem system) => system != null && aloft.TryGetValue(system, out var plume) ? plume : null;

        // The roof over the stack on <paramref name="up"/> in the system's
        // own space, a little under it; false in the open.
        private bool RoofLevel(ParticleSystem system, Vector3 up, out float level)
        {
            level = 0f;
            if (!(roof.OverStack is TunnelRoof.Sample over))
                return false;
            var world = WorldPoint(smoke, over.Point);
            level = Vector3.Dot(SimulationPoint(system, world), up) - RoofBand;
            return true;
        }

        private static bool SameSpace(ParticleSystem a, ParticleSystem b)
        {
            var one = a.main;
            var other = b.main;
            return one.simulationSpace == other.simulationSpace
                   && (one.simulationSpace != ParticleSystemSimulationSpace.Custom || one.customSimulationSpace == other.customSimulationSpace)
                   && (one.simulationSpace != ParticleSystemSimulationSpace.Local || a.transform == b.transform);
        }

        // A point in the space the system simulates in, back in the world.
        internal static Vector3 WorldPoint(ParticleSystem system, Vector3 point)
        {
            var main = system.main;
            switch (main.simulationSpace)
            {
                case ParticleSystemSimulationSpace.Local:
                    return system.transform.TransformPoint(point);
                case ParticleSystemSimulationSpace.Custom when main.customSimulationSpace != null:
                    return main.customSimulationSpace.TransformPoint(point);
                default:
                    return point;
            }
        }

        // A world point in the space the system simulates in (the game moves
        // the world origin, so the stock smoke simulates in a custom space).
        internal static Vector3 SimulationPoint(ParticleSystem system, Vector3 world)
        {
            var main = system.main;
            switch (main.simulationSpace)
            {
                case ParticleSystemSimulationSpace.Local:
                    return system.transform.InverseTransformPoint(world);
                case ParticleSystemSimulationSpace.Custom when main.customSimulationSpace != null:
                    return main.customSimulationSpace.InverseTransformPoint(world);
                default:
                    return world;
            }
        }

        // The game's smoke emitter in world space (its shape's point). Its depth
        // inside the stack differs between locos, so smoke starts here and the
        // narrow-jet zone (see Drift) keeps it inside the stack.
        internal static Vector3 Emitter(ParticleSystem system) =>
            system.transform.TransformPoint(system.shape.position);
    }
}
