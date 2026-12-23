using System;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
    /// <summary>
    /// The chimney plume's look that is not the model's: how the particles
    /// are drawn. The test bed edits it live; the defaults are the tuned values.
    /// </summary>
    internal sealed class PlumeLook
    {
 public float Light = 1.1f;

        /// <summary>
        /// Soft-particle depth fade factor (<c>_InvFade</c> in ChimneySmoke.shader):
        /// 1/m of scene depth behind a billboard before it reaches full opacity.
        /// At the shader's old 0.6 (1.67 m), the chimney's own back wall (~0.25 m
        /// behind the stack axis) erased ~85% of the smoke across the mouth,
        /// making the back rim cut sharply in front of the plume. At 4.5 (~0.22 m),
        /// smoke fills the chimney opening solidly while staying soft against
        /// tunnel walls and terrain.
        /// </summary>
        public float SoftFade = 4.5f;

        /// <summary>The smoke's fraying at its edges, 0 fading evenly.</summary>
        public float Fray = 0.5f;

        public float SkyLight = 1.5f;
        public float SunLight = 0.65f;
        public float MaxLight = 2f;
        public float Wrap = 0.4f;
        public float Relief = 0.6f;
        public float Bulge = 0.1f;
        public float SelfShadow = 0.5f;
        public float Scatter = 0.25f;

        public float Flat = 1f;
        public float Terminator = 0.65f;
        public float ShadeLight = 0.6f;
        public float SunShadow = 0f;
        public float ShadowDensity = 0.05f;

        public float Volume = 1f;
        public float VolumeShape = 1f;
        public float VolumeDensity = 0.03f;

        /// <summary>
        /// Smoke at the camera fades, shown from this far, m, fully from
        /// this (2026-10-21: inside a fast train's trail the view was a flat
        /// white wall of the nearest particles).
        /// </summary>
        public float NearFadeFrom = 0.5f;
        public float NearFadeTo = 4f;

        /// <summary>The light on the plume greyed toward its brightness, 0 to 1.</summary>
        public float LightGrey = 0f;

        public float NightSkyLight = 0.7f;
        public float NightGrey = 0.5f;

        /// <summary>
        /// How far the sun's own light leaves the steam and smoke from sunset
        /// through dusk (PlumeWeather.DirectLight), 0 (as before: all of the
        /// game's light, however low its sun) to 1.
        /// </summary>
        public float TwilightSun = 1f;

        /// <summary>
        /// A plume particle's size, × the plume's width where it is (0.75 until
        /// 2026-10-21, then 0.9, then 0.6: with the trail spreading faster,
        /// its wisps tens of meters wide drew soft; 0.75 again with 1.13's
        /// wisps and spreading, 2026-10-23).
        /// </summary>
        public float FillWidth = 0.65f;

 public float SmokeFillWidth = 0.65f;

        /// <summary>How far out a particle drifts from where it left the stack, × the plume's widening (0.3 until 2026-10-21).</summary>
        public float Disperse = 0.4f;

        /// <summary>
        /// How far a particle's smoke's opacity is shared with those
        /// overlapping it, 0 (each as opaque as the plume) to 1 (PlumeAloft):
        /// at 1 a fresh charge's smoke all but vanished, the wisps covering
        /// only a fifth of their quads.
        /// </summary>
        public float Overlap = 0.5f;

 public float SmokeAsSteamFrom = 0.5f;

 public float WispLargestFrom = 60f;
        public float WispLargestTo = 150f;
        public float SmokeAsSteamTo = 0.85f;


        /// <summary>How far each particle is lit as its part of the plume's surface, × (0 each alone; PlumeAloft.ShapeOf).</summary>
        public float PlumeShape = 0f;

        // The plume as parcels that carry their smoke (PlumeParcels), 1 on:
        // a particle is a lump this share of the plume's envelope across (no
        // smaller than this, m shown), this many kept in each envelope's
        // length, each carrying the model's depth over this area, m², and a
        // light haze's smoke this share of that. In place of each particle as
        // wide and as opaque as the plume (FillWidth, Overlap, WispShare,
        // SmokeAsSteam's sharing).
        public float Parcels = 0f;
        public float ParcelLump = 0.4f;
        public float ParcelLeast = 1f;
        public float ParcelsAcross = 20f;
        public float ParcelArea = 1.2f;
        public float ParcelLightSmoke = 0.09f;

        /// <summary>Black smoke's amount, × steam's for the same depth in the model.</summary>
        public float ParcelDenseSmoke = 0.27f;

        /// <summary>How far a hard beat billows out as its blast is spent: this much wider, m, for each metre from the lip over the jet's length.</summary>
        public float ParcelBlast = 1f;

        /// <summary>How fast the plume's lumps turn over within it, × its rise over its half-width (PlumeParcels.Roll; 0 each keeps its place).</summary>
        public float ParcelRoll = 0.5f;

        /// <summary>Where the plume's optical depth across is this or less its lumps have mixed into an even haze; from the next they stand apart.</summary>
        public float ParcelMixedBelow = 0.3f;
        public float ParcelMixedAbove = 1.5f;

        /// <summary>How far a hard beat's particles leave as one cluster, a core and lobes beside it, 0 (strung up the jet) to 1.</summary>
        public float BeatCluster = 0.85f;

        /// <summary>
        /// A light beat's, in place of <see cref="BeatCluster"/>, the plume's
        /// between by the beat's strength.
        /// </summary>
        public float LightBeatCluster = 0.6f;

        /// <summary>
        /// How far thick steam is drawn as round billows, 0 to 1 (the shader's
        /// second flipbook), from a particle's opacity <see cref="BillowFrom"/>
        /// to <see cref="BillowFull"/>, the wisps as it thins.
        /// </summary>
        public float Billow = 1f;
        public float BillowFrom = 0.3f;
        public float BillowFull = 0.8f;

 public float BillowAge = 1f;

        /// <summary>The surface's up across the particle, ±1 (which way the texture's normal reads).</summary>
        public float BinormalSign = 1f;

        /// <summary>A particle's width while it goes fast through the air, against its size.</summary>
        public float JetWidth = 0.5f;

        /// <summary>The narrow-jet zone above the smoke emitter at most, m (the stack's lip where it is known).</summary>
        public float JetZone = 1f;

        /// <summary>How hard the plume's eddies stir it, ×.</summary>
        public float Eddies = 1f;

        /// <summary>Variation in downwind drift between wisps, ×.</summary>
        public float LocalGusts = 1f;

        /// <summary>How strongly light steam bunches and stretches at idle.</summary>
        public float IdleWisps = 1f;

 public float RollRate = 3.1f;
        public float RollSlows = 1.1f;

 public float Churn = 0.55f;
        public float ChurnFrom = 0.1f;
        public float ChurnTo = 0.5f;

        /// <summary>
        /// Rolling steam: a particle drawn with coal smoke's puffs, its quad
        /// × this. Fitted inside the circle the shader reads (2026-12-01),
        /// they cover 0.48 of their frame's width where the steam's cover
        /// 0.59 (the share ChimneyPlume.VisibleShare sizes the column by),
        /// and the coal smoke's column drew a fifth narrow at the lip
        /// (Gemini, job 3565: 0.9 D at half a diameter up, RGS 20's 1.4).
        /// </summary>
        public float ChurnSize = 1.22f;

        /// <summary>
        /// Rolling steam: how far the plume's far side from the sun shades its
        /// puffs, 0 to 1. 0.5 until 2026-12-01; see <see cref="RollShade"/>.
        /// </summary>
        public float SixPlume = 0.6f;

        /// <summary>
        /// Rolling steam: the sun's light a puff scatters into its shade, 0 to
        /// 1 (at 0.6 its lobes hardly showed; 0.35 matched the photos' shade).
        /// 0.4 until 2026-12-01, then 0.25 with <see cref="SixPlume"/> 0.8;
        /// eased to 0.36 / 0.6 (with <see cref="Terminator"/> 0.65) so bright
        /// white oil-fired steam keeps cool shaded folds without a sharp
        /// straight terminator line down the column.
        /// </summary>
        public float RollShade = 0.36f;

 public float ThickFloor = 0.05f;

        /// <summary>Development: rolling steam's opacity drawn red, × this (0 off), to find faint coverage.</summary>
        public float DebugAlpha = 0f;

        /// <summary>Development: the cloud and sooty core hidden (above 0), to time what drawing them costs.</summary>
        public float HidePlume = 0f;

        /// <summary>Development: the jet's streaks hidden (above 0).</summary>
        public float HideJet = 0f;

        /// <summary>Development: the heat shimmer hidden (above 0).</summary>
        public float HideHeat = 0f;

        /// <summary>
        /// Development: the smoke at half resolution laid over the scene as
        /// 1, a magenta tint over the whole screen; 2, its coverage in red;
        /// 3, the scene's depth in green and the half-size depth in blue,
        /// each a hundredth per meter (<see cref="PlumeOffscreen"/>); 0 off.
        /// </summary>
        public float OffscreenDebug = 0f;

        /// <summary>Front-to-back tiled compute renderer for rolling six-way smoke (1 on, 0 rasterizer fallback).</summary>
        public float TileRender = 1f;

        /// <summary>Adaptive VRS shading (1 auto: 1x1 &lt;900K px, 2x2 at 1080p-1440p, 4x4 indirect at &gt;1440p/4K; 2 force 2x2; 3 force 4x4; 0 force 1x1).</summary>
        public float TileVrs = 1f;

        /// <summary>
        /// Screens of at least this many million pixels draw Medium's and
        /// Low's smoke at half resolution (<see cref="PlumeOffscreen"/>);
        /// smaller ones draw it at full resolution with fewer particles, as
        /// in VR. The half-resolution pass costs its own: a half-size depth
        /// copy, two targets and a full-screen lay-over. At 1920x1080 that
        /// outweighed the blending it saved and Medium ran slower than High
        /// (#162, SpecterMobile: 9.15 against 8.80 ms); at 6400x3600 it saved
        /// up to 15 ms. The sweep against screen size (#162, SpecterMobile and
        /// Specdesk) found full resolution faster at 1080p and 1440p, 4K
        /// even, and half faster at 6400x3600, so halving starts at 4K
        /// (8.3 million pixels). 0 always halves where it can.
        /// </summary>
        public float HalfResolutionFrom = 8f;

        /// <summary>
        /// Rolling steam: the share of the sun's light scattered into a puff's
        /// shade that takes the sky's color rather than the sun's, 0 to 1
        /// (none drew a dawn's whole plume peach; 0.6 tinted a day's plume blue-gray).
        /// </summary>
        public float ShadeSky = 0.3f;

 public float RiseShown = 0.7f;

        /// <summary>
        /// Share of buoyant rise right at the stack lip (0 to 1), ramping back
        /// to 1 by 12 m up so fast chuffs brake sharply near the stack while
        /// towering plumes aloft keep full lift.
        /// </summary>
        public float NearRise = 0.5f;

        /// <summary>
        /// Exponent on a beat's blowdown flow when computing launch speed
        /// (1 linear; 0.4–0.5 nozzle velocity ~ sqrt(delta-p) so the whole blowdown
        /// pulse launches fast together instead of only its first particle).
        /// </summary>
        public float BlastSpeedPower = 0.4f;

        /// <summary>
        /// While working, the between-beats stream's spread share above the lip
        /// and opacity share against a chuff beat (0 to 1; 1 = same solid cone as beats).
        /// </summary>
        public float StreamWidth = 0.88f;
        public float StreamOpacity = 0.9f;

        /// <summary>
        /// Radial jet shear layer (0 off, 1 on): continuous core-to-edge drag
        /// and width gradient around the near-stack jet.
        /// </summary>
        public float JetShear = 1f;
        public float CoreDrag = 0.78f;
        public float RimDrag = 1.22f;
        public float RimSpeed = 0.65f;
        public float RimPeel = 0.22f;
        public float RimOpacity = 0.94f;
        public float RimVeil = 0.88f;
        public float CoreWidth = 0.85f;
        public float RimWidth = 1f;

        /// <summary>
        /// Propagating chuff surge wave through one continuous plume (0 off, 1 on):
        /// every beat sends a smooth momentum wave up through the existing smoke
        /// column (fastest in the center, rolling outward on the shoulders).
        /// </summary>
        public float SurgeWave = 1f;
        public float SurgeBoost = 14f;
        public float SurgeBulge = 1.1f;
        public float SurgeDecay = 2.8f;
        public float SurgeFocus = 0.55f;
        public float SurgeRoll = 3.6f;

 public float WispBelow = 0.15f;
        public float WispAbove = 0.6f;

 public float WispFrayEdge = 0.5f;

 public float WispAgeFrom = 0.2f;
        public float WispAgeTo = 0.45f;
        // Limit the rounded trail at speed; 0 retains the stationary handoff.
        public float PuffTrail = 10f;
        // The beats' puffs and what leaves between them as one mixture
        // (PlumeModel.AsOne); 0 for each its own, as until 2026-11-12.
        public float OneExhaust = 1f;
        public float Unmixed = 1f;
        public float UnmixCore = 0.35f;
        public float UnmixSide = 0.8f;
        public float UnmixRandom = 0.35f;
        public float UnmixTime = 7f;
        // Development comparison with the old, mismatched steam priorities
        // (0: the game's own steam keeps its sorting orders, and the engine's
        // steam the mod draws is all drawn over the plume).
        public float MatchSteamOrder = 1f;

        /// <summary>
        /// Rolling steam: how far a wisp blends to its next frame, 0 to 1 (0:
        /// it steps, as the plume's flipbook did on 2026-10-21).
        /// </summary>
        public float WispBlend = 0f;

 public float WispSheet = 1f;

        /// <summary>
        /// Rolling steam: 1, each wisp keeps its own row of the sheet, from a
        /// frame of its own past the young compact ones; 0, the whole sheet
        /// in turn (WispSheet), one row blending into another, its strands
        /// fading out and others in (Sol, 2026-10-23: the light firing's
        /// flashing; its trail crisper, its curls clearer).
        /// </summary>
        public float WispCoherence = 1f;

 public float WispHold = 0f;

 public float WispFadeFrom = 0.8f;

 public float ThinWispAgeFrom = 0.1f;
        public float ThinWispAgeTo = 0.3f;
        public float LongPuffsFrom = 0.6f;
        public float LongPuffsBy = 1f;

        /// <summary>
        /// Rolling steam: 1, the dead dropped before the particles are set,
        /// so each keeps its own custom data (Sol, 2026-10-23); 0, a survivor
        /// moved into a dead one's place drew its wisp for a frame.
        /// </summary>
        public float StableParticleData = 1f;

 public float WispBaked = 1f;

        /// <summary>
        /// Rolling steam: 1, each wisp at its own turn, any way, slowly
        /// spinning, as 1.13's; 0, its particle's, near upright as the puffs:
        /// all its strands lay one way, a grain round a rope (2026-10-23).
        /// </summary>
        public float WispTurn = 1f;

 public float WispSpin = 0.3f;
        public float WispSpinEase = 1f;

        /// <summary>Those wisps lit as 1.13 lit them (WispPuffLit 0): its plume light.</summary>
        public float WispBakedLight = 1.6f;

        /// <summary>
        /// Rolling steam: 1, those wisps lit as the puffs are, as a puff of the
        /// flipbook's mean six ways' light, at WispPuffLight of it (by 1.13's
        /// light the wisps were tan and the puffs white, and each puff handing
        /// off drew a pale disc with a tan rim).
        /// </summary>
        public float WispPuffLit = 1f;
        public float WispPuffLight = 1f;

 public float WispShare = 0f;

 public float WispRelief = 1f;
        public float WispBulge = 0.4f;
        public float WispScatter = 0.5f;
        public float WispSunLight = 0.9f;

        /// <summary>Rolling steam: opacity below this is drawn as none (a pixel dropped unblended, the plume's cost mostly the blending).</summary>
        public float LeastOpacity = 0.002f;

 public float Fringe = 0.8f;
        public float FringeCore = 0.5f;

 public float Upright = 1f;
        public float Grow = 1f;
        public float WispReach = 1f;

        /// <summary>
        /// Steam around the engine (SteamVents): how hard every source
        /// blows, ×; how fast the air mixes in, ×; each parcel's opacity's
        /// depth, ×; its drawn width, × its mixture's; how fast its warmth
        /// lifts it, ×; how fast it rolls, × the plume's; and how far its
        /// edge frays into strands, 0 to 1.
        /// </summary>
        public float VentStrength = 1f;
        public float VentMixing = 1f;
        public float VentDensity = 1f;
        public float VentFill = 1.6f;
        public float VentRise = 1f;
        public float VentRoll = 2f;
        public float VentEdge = 0.5f;

        /// <summary>How closely to space steam from a slow leak near the camera, 0 to 1.</summary>
        public float WeepDetail = 1f;

        /// <summary>Steam around the engine: a dry jet's clear core, × its kind's.</summary>
        public float VentClear = 1f;

        /// <summary>Rolling steam: a fringe's strands' opacity, × its particle's wisp's, 0 to 1.</summary>
        public float FringeShare = 1f;

        /// <summary>
        /// Rolling steam: a particle is fringed from this far on the plume's
        /// silhouette (its way out from the plume's middle across the view, ×
        /// how far out; PlumeAloft.ExtraOf), wholly by the next: over the
        /// plume's faces turned toward the view the strands veiled its lobes.
        /// Set for the measure across the plume (<see cref="ShapeAcross"/>):
        /// from its age band's middle, 0.45 and 0.8, along the trail too it
        /// measured particles further out, and across at those a puff frayed
        /// a tenth as much (2026-10-24: as many fray from 0.3 and 0.55).
        /// </summary>
        public float FringeRimFrom = 0.3f;
        public float FringeRimTo = 0.55f;

        /// <summary>
        /// Rolling steam: dark smoke's fringe, in place of <see cref="Fringe"/>,
        /// <see cref="FringeRimFrom"/>, <see cref="FringeRimTo"/> and
        /// <see cref="FringeCore"/>, set by each particle's color, steam's
        /// white to coal smoke's dark (the shader's Smoky). Coal smoke's edge
        /// is thin and see-through (Cass Shay 6, RGS 20 at Durango), where
        /// steam's lobes in cold air are crisp: frayed so for all, the
        /// smoke's edge was the closest to the real and the cold steam's
        /// lobes blurred (Gemini, jobs 3549 and 3550, 2026-12-01).
        /// </summary>
        public float SmokeFringe = 1f;
        public float SmokeFringeRimFrom = 0.2f;
        public float SmokeFringeRimTo = 0.45f;
        public float SmokeFringeCore = 0.8f;

 public float ShapeAcross = 1f;

 public float ShapeSmoothing = 1f;

 public float SootAlbedo = 0.095f;

        /// <summary>
        /// The smoke's width as it leaves the lip, × the stack's bore.
        /// </summary>
        public float LipWidth = 1.1f;

        /// <summary>
        /// A light beat's width at the lip, × the bore, in place of
        /// <see cref="LipWidth"/>, the plume's between by the beat's strength,
        /// as its spread (<see cref="LightSpread"/>).
        /// </summary>
        public float LightLipWidth = 1.1f;

 public float Neck = 0f;

        /// <summary>
        /// Past the neck, how fast the smoke's least width grows, m of radius
        /// a metre.
        /// </summary>
        public float NeckSpread = 0.26f;

        /// <summary>
        /// A light beat's spread, m of radius a metre, in place of
        /// <see cref="NeckSpread"/>, which is a hard one's.
        /// </summary>
        public float LightSpread = 0.14f;

        /// <summary>
        /// The particles leaving between beats, × the model's, while working
        /// (the blower's alone, standing, stays at the model's).
        /// </summary>
        public float StreamParticles = 2f;

        /// <summary>
        /// A light beat's, in place of <see cref="StreamParticles"/>, by the
        /// beat's strength.
        /// </summary>
        public float LightStreamParticles = 2.4f;

        /// <summary>
        /// Past this far from the stack, m, the stream's particles beyond the
        /// model's (<see cref="StreamParticles"/>: more, for a full column at
        /// the lip) retire by their seed over <see cref="StreamRetireOver"/> m,
        /// those kept drawn as dense as the ones they stand for: above, the
        /// plume is wide enough without them, and they lived the whole trail
        /// (reviews of 39613296, 2026-12-04: a fifth of the plume's cost).
        /// </summary>
        public float StreamRetireFrom = 10f;

        /// <summary>The distance over which <see cref="StreamRetireFrom"/>'s surplus goes, m; 0 keeps them all.</summary>
        public float StreamRetireOver = 6f;

 public float ShimmerStrength = 0.026f;

 public float ShimmerSize = 0.75f;

        /// <summary>The shimmer's particles a second while it shows.</summary>
        public float ShimmerRate = 20f;

        /// <summary>How long a shimmer particle lives, s (1.2 to 1.8 until 2026-10-17: it ended just past the bend).</summary>
        public float ShimmerLife = 3f;

        /// <summary>How fast the shimmer weakens as it widens: its strength as its starting width over its width to this power.</summary>
        public float ShimmerDiffuse = 1f;

        public PlumeLook Copy() => (PlumeLook)MemberwiseClone();
    }

 internal static class PlumeCurrent
    {
        /// <summary>The model's tuning every plume uses.</summary>
        public static readonly PlumeTuning Tuning = new PlumeTuning();

        /// <summary>The plume's look every plume uses.</summary>
        public static readonly PlumeLook Look = new PlumeLook();

        /// <summary>Bumped when a look setting that plumes apply once (their materials) changes.</summary>
        public static int LookVersion { get; private set; }

        internal static void LookChanged() => LookVersion++;
    }
}
