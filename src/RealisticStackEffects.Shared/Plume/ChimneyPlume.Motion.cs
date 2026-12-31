using System.Collections.Generic;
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
        internal const float DrawnEdge = 0.80f;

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
            var count = Particles(system, ref buffer);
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

        private static int Particles(ParticleSystem system, ref ParticleSystem.Particle[] buffer)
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
            // The cloud and its sooty core are read into their own pass, for the worker.
            var pass = aloft.TryGetValue(system, out var plume) ? PassOf(system) : null;
            var count = pass != null ? Particles(system, ref pass.Buffer) : Particles(system, ref buffer);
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
            if (pass != null)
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
                pass.Air = new PlumeAloft.Air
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
#if !PUBLIC_RELEASE
                    Probed = UnmixProbe.Follows(this, unmixGate),
#endif
                };
                if (count > SmokeCounts)
                    StackHost.SmokeInTheAir();
                pass.System = system;
                pass.Plume = plume;
                pass.Count = count;
                pass.Emitter = emitter;
                pass.Axis = axis;
                pass.Zone = zone;
                pass.ZoneTop = zoneTop;
                pass.Carried = carried;
                pass.Step = Time.deltaTime;
                pass.Time = Time.time;
                pass.Compact = Look.StableParticleData > 0.5f;
                pass.Tiled = PlumeTileRenderer.Active;
                pass.Wisps = rollingPuffs > 0;
                pass.Bounded = pass.Tiled && system == smoke;
                if (!pass.Compact && !pass.Tiled)
                {
                    system.GetCustomParticleData(pass.Shape, ParticleSystemCustomData.Custom1);
                    system.GetCustomParticleData(pass.Extra, ParticleSystemCustomData.Custom2);
                }
                if (passLight && volume != null)
                    pass.ToVolume = volume.From(system);
                pass.Taken = true;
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

        // The cloud's or sooty core's particles, on the worker: held thin in
        // the narrow-jet zone and moved with the stack as Drift does there;
        // above it carried as the plume. Those due their turn, nearly all the
        // work, are shared between threads where they are many.
        private void Carry(CloudPass pass)
        {
            var plume = pass.Plume;
            var buffer = pass.Buffer;
            var carried = pass.Carried;
            var axis = pass.Axis;
            plume.Begin(in pass.Air, pass.Count, pass.Time);
            if (pass.Due.Length < pass.Count)
                pass.Due = new CloudPass.Turn[Mathf.NextPowerOfTwo(pass.Count)];
            var due = 0;
            for (var i = 0; i < pass.Count; i++)
            {
                // In its place in the buffer: copied out and back, 132
                // bytes each way for every particle every pass.
                ref var particle = ref buffer[i];
                var drawnPos = particle.position + particle.velocity * pass.Step;
                var inZone = InZone(drawnPos, pass.Emitter, axis, pass.Zone);
                if (inZone)
                {
                    var upward = Mathf.Max(Vector3.Dot(particle.velocity - carried, axis), MinZoneRise);
                    particle.velocity = carried + axis * upward;
                    drawnPos = particle.position + particle.velocity * pass.Step;
                }
                if (plume.Turn(ref particle, inZone, i))
                {
                    ref var turn = ref pass.Due[due++];
                    turn.Place = i;
                    turn.InZone = inZone;
                    turn.DrawnAt = drawnPos;
                    turn.Age = plume.LastAge;
                }
                plume.Note(i);
            }
            var parts = plume.Divides ? Mathf.Clamp(due / CloudPass.FewestInPart, 1, CloudPass.MostParts) : 1;
            if (parts == 1)
            {
                var tally = default(PlumeAloft.Tally);
                CarryDue(pass, 0, due, ref tally);
                plume.Add(in tally);
            }
            else
            {
                pass.Divide(this, due, parts);
            }
            var kept = 0;
            for (var i = 0; i < pass.Count; i++)
            {
                if (pass.Compact && buffer[i].remainingLifetime <= 0f)
                    continue;
                if (kept != i)
                {
                    plume.Keep(i, kept);
                    buffer[kept] = buffer[i];
                }
                kept++;
            }
            pass.Count = kept;
            plume.End();
        }

        // Works out the particles due their turn from one to another of the
        // pass's list: nothing but they, their records and the tally is written.
        private void CarryDue(CloudPass pass, int from, int to, ref PlumeAloft.Tally tally)
        {
            var plume = pass.Plume;
            var buffer = pass.Buffer;
            var axis = pass.Axis;
            var zoneTop = pass.ZoneTop;
            var up = pass.Air.Up;
            for (var d = from; d < to; d++)
            {
                ref var turn = ref pass.Due[d];
                ref var particle = ref buffer[turn.Place];
                var record = plume.At(turn.Place);
                var inZone = turn.InZone;
                var offset = turn.DrawnAt - zoneTop;
                var height = Vector3.Dot(offset, up);
                var along = Vector3.Dot(offset, axis);
                var horiz = (offset - axis * along).magnitude;
                var above = inZone ? along : offset.magnitude;
                plume.Work(ref particle, record, turn.Age, height,
                    Least(inZone ? along : Mathf.Max(0f, height), plume.HardOf(record, beatHard), record.Parcel.Surge, record.Parcel.Radial),
                    Widest(inZone ? along : height, horiz), inZone, above, ref tally);
                if (inZone || height >= 2f)
                    continue;
                var nextOffset = particle.position + particle.velocity * pass.Step - zoneTop;
                var nextHeight = Vector3.Dot(nextOffset, up);
                var nextAlong = Vector3.Dot(nextOffset, axis);
                var nextHoriz = (nextOffset - axis * nextAlong).magnitude;
                var nextWidest = Widest(nextHeight, nextHoriz);
                if (particle.startSize > nextWidest)
                    particle.startSize = nextWidest;
            }
        }

        // The values written for the shader beside the pass's particles, and
        // where they are, for the tiled renderer.
        private void Describe(CloudPass pass)
        {
            var plume = pass.Plume;
            var buffer = pass.Buffer;
            var shape = pass.Shape;
            var extra = pass.Extra;
            if (pass.Compact || pass.Tiled)
            {
                Size(shape, pass.Count);
                Size(extra, pass.Count);
            }
            var longFrom = Mathf.Min(Look.LongPuffsFrom, Look.LongPuffsBy - 0.01f);
            var invLongSpan = 1f / (Look.LongPuffsBy - longFrom);
            var wispSpin = Look.WispSpin;
            var wispSpinEase = Look.WispSpinEase;
            var filled = Mathf.Min(pass.Count, Mathf.Min(shape.Count, extra.Count));
            var low = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var high = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var widest = 0f;
            for (var i = 0; i < filled; i++)
            {
                ref var particle = ref buffer[i];
                var record = plume.At(i);
                var age = particle.startLifetime - particle.remainingLifetime;
                var position = particle.position;
                if (pass.Wisps)
                {
                    var hard = Mathf.SmoothStep(0f, 1f, (plume.HardOf(record, beatHard) - longFrom) * invLongSpan);
                    shape[i] = plume.WispOf(record, age, wispSpin, wispSpinEase, hard);
                }
                else if (pass.Air.Shape)
                {
                    shape[i] = record.Shape;
                }
                extra[i] = plume.ExtraOf(record, age, position);
                if (!pass.Bounded)
                    continue;
                if (position.x < low.x) low.x = position.x;
                if (position.y < low.y) low.y = position.y;
                if (position.z < low.z) low.z = position.z;
                if (position.x > high.x) high.x = position.x;
                if (position.y > high.y) high.y = position.y;
                if (position.z > high.z) high.z = position.z;
                if (particle.startSize > widest) widest = particle.startSize;
            }
            pass.Low = low;
            pass.High = high;
            pass.Widest = widest;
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
