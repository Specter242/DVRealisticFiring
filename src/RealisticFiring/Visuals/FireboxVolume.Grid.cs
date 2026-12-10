using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticFiring.Visuals
{
    internal sealed partial class FireboxVolume
    {
        // Adaptive analytic compute raymarching with 2D bed/flow pre-bake,
        // 3D jet-field bake, and coarse 16x16x24 empty-space skip grid.
        internal static float UseGrid = 1f;
        internal static float UsePortal = 1f;
        internal static float UseAdaptive = 1f;
        internal static float UseVrs4 = 1f;           // 1 = auto (VRS4 at >=1080p), 2 = force VRS4, 0 = force VRS2
        internal static float ContrastThresh = 0.105f; // Perceptual Reinhard [0,1] contrast threshold for 2x2 flame edges
        internal static float BehindThresh = 0.03f;    // Perceptual behind-silhouette diff threshold for 1x1 depth edges
        internal static float AdaptiveStepScale = 1.35f; // >1440p coarse step multiplier (covered by 2x2 QuadBlend + EdgeMean)

        private const int BedW = 64;
        private const int BedH = 96;
        private const int FlowBakeSize = 32;
        private const int SkipW = 16;
        private const int SkipH = 16;
        private const int SkipD = 24;
        private const int JetW = 24;
        private const int JetH = 16;
        private const int JetD = 24;
        private const float SkipGridInterval = 0.1f;
        private const float JetGridInterval = 0.05f;
        private const float GridIdleReleaseSeconds = 2f;

        private static readonly int NoiseId = Shader.PropertyToID("_Noise");
        private static readonly int CullModeId = Shader.PropertyToID("_CullMode");
        private static readonly int ZTestModeId = Shader.PropertyToID("_ZTestMode");

        private static readonly int BedBakeAOutId = Shader.PropertyToID("_BedBakeAOut");
        private static readonly int BedBakeBOutId = Shader.PropertyToID("_BedBakeBOut");
        private static readonly int BedBakeSpotOutId = Shader.PropertyToID("_BedBakeSpotOut");
        private static readonly int FlowBakeAOutId = Shader.PropertyToID("_FlowBakeAOut");
        private static readonly int FlowBakeBOutId = Shader.PropertyToID("_FlowBakeBOut");
        private static readonly int SkipGridOutId = Shader.PropertyToID("_SkipGridOut");
        private static readonly int JetGridOutId = Shader.PropertyToID("_JetGridOut");
        private static readonly int JetConeOutId = Shader.PropertyToID("_JetConeOut");

        private static FireboxVolume lastSyncedVolume;
        private static ComputeShader lastSyncedShader;
        private static int lastSyncedConstantsVersion = int.MinValue;
        private static int lastSyncedFrame = -1;

        private RenderTexture bedBakeA;
        private RenderTexture bedBakeB;
        private RenderTexture bedBakeSpot;
        private RenderTexture flowBakeA;
        private RenderTexture flowBakeB;
        private RenderTexture skipGrid;
        private RenderTexture jetGrid;
        private RenderTexture jetCone;
        private ComputeShader gridShaderBound;
        private int bedBakeKernel = -1;
        private int skipGridKernel = -1;
        private int jetGridKernel = -1;
        private float gridLastUsedAt;
        private float skipNextBakeAt;
        private float jetNextBakeAt;
        private bool gridReady;

        /// <summary>Whether the 2D bed/flow fields and coarse skip/jet grids are baked and ready for compute raymarching.</summary>
        internal bool UsingGrid => gridReady && UseGrid > 0.5f && UseAdaptive > 0.5f;

        internal RenderTexture BedBakeA => bedBakeA;
        internal RenderTexture BedBakeB => bedBakeB;
        internal RenderTexture BedBakeSpot => bedBakeSpot;
        internal RenderTexture FlowBakeA => flowBakeA;
        internal RenderTexture FlowBakeB => flowBakeB;
        internal RenderTexture SkipGrid => skipGrid;
        internal RenderTexture JetGrid => jetGrid;
        internal RenderTexture JetCone => jetCone;
        internal Texture VolumeNoise => material != null ? material.GetTexture(NoiseId) : null;
        internal Texture ZonesATex => zonesA != null ? (Texture)zonesA : Texture2D.blackTexture;
        internal Texture ZonesBTex => zonesB != null ? (Texture)zonesB : Texture2D.blackTexture;
        internal Texture BedReliefTex => bed != null && bed.ReliefTexture != null ? (Texture)bed.ReliefTexture : Texture2D.blackTexture;
        internal Texture FlowATex => flowA != null ? (Texture)flowA : Texture2D.blackTexture;
        internal Texture FlowAPrevTex => flowAPrev != null ? (Texture)flowAPrev : Texture2D.blackTexture;
        internal Texture FlowBTex => flowB != null ? (Texture)flowB : Texture2D.blackTexture;
        internal Transform BoxTransform => box;
        internal Mesh ActiveMesh => boxFilter != null ? boxFilter.sharedMesh : null;
        internal bool UsingPortal => usingPortal;
        internal bool IsDoorOpen => DoorOpen();
        internal Vector4 ActiveHolePlane => limitOff ? Vector4.zero : holePlane;
        internal Vector4 HoleAcross => holeAcross;
        internal Vector4 HoleUp => holeUp;

        private bool EnsureGridTextures()
        {
            if (bedBakeA != null && bedBakeB != null && bedBakeSpot != null
                && flowBakeA != null && flowBakeB != null
                && skipGrid != null && jetGrid != null && jetCone != null
                && bedBakeA.IsCreated() && bedBakeB.IsCreated() && bedBakeSpot.IsCreated()
                && flowBakeA.IsCreated() && flowBakeB.IsCreated()
                && skipGrid.IsCreated() && jetGrid.IsCreated() && jetCone.IsCreated())
                return true;

            DisposeGrid();
            bedBakeA = Create2DRT("RealisticFiring firebox bed bake A", BedW, BedH, RenderTextureFormat.ARGBHalf);
            bedBakeB = Create2DRT("RealisticFiring firebox bed bake B", BedW, BedH, RenderTextureFormat.ARGBHalf);
            bedBakeSpot = Create2DRT("RealisticFiring firebox bed bake spot", BedW, BedH, RenderTextureFormat.ARGBHalf);
            flowBakeA = Create2DRT("RealisticFiring firebox flow bake A", FlowBakeSize, FlowBakeSize, RenderTextureFormat.ARGBHalf);
            flowBakeB = Create2DRT("RealisticFiring firebox flow bake B", FlowBakeSize, FlowBakeSize, RenderTextureFormat.RGHalf);
            skipGrid = Create3DRT("RealisticFiring firebox skip grid", SkipW, SkipH, SkipD, RenderTextureFormat.RGHalf);
            jetGrid = Create3DRT("RealisticFiring firebox jet grid", JetW, JetH, JetD, RenderTextureFormat.ARGBHalf);
            var coneFmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf)
                ? RenderTextureFormat.RHalf : RenderTextureFormat.RGHalf;
            jetCone = Create3DRT("RealisticFiring firebox jet cone", JetW, JetH, JetD, coneFmt);
            if (bedBakeA == null || bedBakeB == null || bedBakeSpot == null
                || flowBakeA == null || flowBakeB == null
                || skipGrid == null || jetGrid == null || jetCone == null)
            {
                DisposeGrid();
                return false;
            }
            return true;
        }

        private static RenderTexture Create2DRT(string name, int w, int h, RenderTextureFormat format)
        {
            if (!SystemInfo.SupportsRenderTextureFormat(format))
                return null;
            var rt = new RenderTexture(w, h, 0, format, RenderTextureReadWrite.Linear)
            {
                name = name,
                dimension = TextureDimension.Tex2D,
                enableRandomWrite = true,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                useMipMap = false,
                autoGenerateMips = false,
            };
            if (!rt.Create())
            {
                Destroy(rt);
                return null;
            }
            return rt;
        }

        private static RenderTexture Create3DRT(string name, int w, int h, int d, RenderTextureFormat format)
        {
            if (!SystemInfo.SupportsRenderTextureFormat(format))
                return null;
            var rt = new RenderTexture(w, h, 0, format, RenderTextureReadWrite.Linear)
            {
                name = name,
                dimension = TextureDimension.Tex3D,
                volumeDepth = d,
                enableRandomWrite = true,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                useMipMap = false,
                autoGenerateMips = false,
            };
            if (!rt.Create())
            {
                Destroy(rt);
                return null;
            }
            return rt;
        }

        private void ReleaseGridIfIdle()
        {
            if (bedBakeA != null && Time.unscaledTime - gridLastUsedAt > GridIdleReleaseSeconds)
                DisposeGrid();
            gridReady = false;
        }

        private void DisposeGrid()
        {
            gridReady = false;
            skipNextBakeAt = 0f;
            jetNextBakeAt = 0f;
            if (lastSyncedVolume == this)
            {
                lastSyncedVolume = null;
                lastSyncedFrame = -1;
            }
            if (bedBakeA != null) { bedBakeA.Release(); Destroy(bedBakeA); bedBakeA = null; }
            if (bedBakeB != null) { bedBakeB.Release(); Destroy(bedBakeB); bedBakeB = null; }
            if (bedBakeSpot != null) { bedBakeSpot.Release(); Destroy(bedBakeSpot); bedBakeSpot = null; }
            if (flowBakeA != null) { flowBakeA.Release(); Destroy(flowBakeA); flowBakeA = null; }
            if (flowBakeB != null) { flowBakeB.Release(); Destroy(flowBakeB); flowBakeB = null; }
            if (skipGrid != null) { skipGrid.Release(); Destroy(skipGrid); skipGrid = null; }
            if (jetGrid != null) { jetGrid.Release(); Destroy(jetGrid); jetGrid = null; }
            if (jetCone != null) { jetCone.Release(); Destroy(jetCone); jetCone = null; }
        }

        private void UpdateGrid(bool closed)
        {
            // Behind a completely shut door, the 2-triangle portal quad with ZTest LEqual
            // already rejects 99.5% of pixels in hardware (~0.10 ms), so skip compute bakes.
            if (closed || UseGrid < 0.5f || UseAdaptive < 0.5f || !SystemInfo.supportsComputeShaders)
            {
                gridReady = false;
                return;
            }
            var cs = PlumeAssets.FireboxVolumeGridShader;
            if (cs == null || material == null)
            {
                gridReady = false;
                return;
            }
            if (gridShaderBound != cs)
            {
                gridShaderBound = cs;
                bedBakeKernel = cs.HasKernel("BakeBedFields") ? cs.FindKernel("BakeBedFields") : -1;
                skipGridKernel = cs.HasKernel("BakeSkipGrid") ? cs.FindKernel("BakeSkipGrid") : -1;
                jetGridKernel = cs.HasKernel("BakeJetGrid") ? cs.FindKernel("BakeJetGrid") : -1;
            }
            if (bedBakeKernel < 0 || skipGridKernel < 0 || jetGridKernel < 0)
            {
                gridReady = false;
                return;
            }
            var noise = material.GetTexture(NoiseId);
            if (noise == null || !EnsureGridTextures())
            {
                gridReady = false;
                return;
            }
            gridLastUsedAt = Time.unscaledTime;

            FireColors.Publish();
            SyncComputeUniforms(cs, force: true);

            // Pass 1: 64x96 2D bed fields + 32x32 pre-blended flow (~0.01 ms)
            cs.SetTexture(bedBakeKernel, NoiseId, noise);
            cs.SetTexture(bedBakeKernel, ZonesBId, ZonesBTex);
            cs.SetTexture(bedBakeKernel, BedReliefId, BedReliefTex);
            cs.SetTexture(bedBakeKernel, FlowAId, FlowATex);
            cs.SetTexture(bedBakeKernel, FlowAPrevId, FlowAPrevTex);
            cs.SetTexture(bedBakeKernel, FlowBId, FlowBTex);
            cs.SetTexture(bedBakeKernel, BedBakeAOutId, bedBakeA);
            cs.SetTexture(bedBakeKernel, BedBakeBOutId, bedBakeB);
            cs.SetTexture(bedBakeKernel, BedBakeSpotOutId, bedBakeSpot);
            cs.SetTexture(bedBakeKernel, FlowBakeAOutId, flowBakeA);
            cs.SetTexture(bedBakeKernel, FlowBakeBOutId, flowBakeB);
            cs.Dispatch(bedBakeKernel, BedW / 8, BedH / 8, 1);

            // Pass 2: 16x16x24 coarse skip grid (~0.015 ms, conservative hull refreshed at 10 Hz)
            var now = Time.unscaledTime;
            if (!gridReady || now >= skipNextBakeAt)
            {
                cs.SetTexture(skipGridKernel, ZonesAId, ZonesATex);
                cs.SetTexture(skipGridKernel, ZonesBId, ZonesBTex);
                cs.SetTexture(skipGridKernel, BedReliefId, BedReliefTex);
                cs.SetTexture(skipGridKernel, FlowBId, FlowBTex);
                cs.SetTexture(skipGridKernel, SkipGridOutId, skipGrid);
                cs.Dispatch(skipGridKernel, SkipW / 4, SkipH / 4, SkipD / 4);
                skipNextBakeAt = now + SkipGridInterval;
            }

            // Pass 3: 24x16x24 jet-field 3D bake (~0.006 ms, refreshed at 20 Hz when over-fire jets blow)
            if (material.GetFloat(JetCountId) > 0.5f && (!gridReady || now >= jetNextBakeAt))
            {
                cs.SetTexture(jetGridKernel, NoiseId, noise);
                cs.SetTexture(jetGridKernel, JetGridOutId, jetGrid);
                cs.SetTexture(jetGridKernel, JetConeOutId, jetCone);
                cs.Dispatch(jetGridKernel, JetW / 4, JetH / 4, JetD / 4);
                jetNextBakeAt = now + JetGridInterval;
            }

            gridReady = true;
        }

        internal void SyncComputeUniforms(ComputeShader cs, bool force = false)
        {
            if (cs == null || material == null)
                return;

            var frame = Time.frameCount;
            if (!force && lastSyncedVolume == this && lastSyncedShader == cs && lastSyncedFrame == frame)
                return;

            var needConstants = lastSyncedVolume != this
                             || lastSyncedShader != cs
                             || lastSyncedConstantsVersion != constantsVersion;

            if (needConstants)
            {
                cs.SetVector(BoxSizeId, boxSize);
                cs.SetVector(BedSId, bedS);
                cs.SetVector(BedTId, bedT);
                cs.SetVector(ArchLineId, material.GetVector(ArchLineId));
                cs.SetVector(ArchFlameId, material.GetVector(ArchFlameId));
                cs.SetVector(ArchBendId, material.GetVector(ArchBendId));
                cs.SetVector(ArchFlowId, material.GetVector(ArchFlowId));
                cs.SetFloat(JetClearId, material.GetFloat(JetClearId));
                cs.SetFloat(BedRiseId, material.GetFloat(BedRiseId));
                cs.SetFloat(GlowId, material.GetFloat(GlowId));
                cs.SetFloat(FlameDensityId, material.GetFloat(FlameDensityId));
                cs.SetFloat(SmokeAlbedoId, material.GetFloat(SmokeAlbedoId));
                cs.SetFloat(SmokeLightId, material.GetFloat(SmokeLightId));
                cs.SetFloat(SharpId, material.GetFloat(SharpId));
                cs.SetFloat(NoiseTileId, material.GetFloat(NoiseTileId));
                cs.SetFloat(SheetLowId, material.GetFloat(SheetLowId));
                cs.SetFloat(SheetHighId, material.GetFloat(SheetHighId));
                cs.SetFloat(CarpetId, material.GetFloat(CarpetId));
                cs.SetFloat(StretchId, material.GetFloat(StretchId));
                cs.SetFloat(MixSheetsId, material.GetFloat(MixSheetsId));
                cs.SetFloat(MixCurlsId, material.GetFloat(MixCurlsId));
                cs.SetFloat(MixLobesId, material.GetFloat(MixLobesId));
                cs.SetFloat(HeatScaleId, material.GetFloat(HeatScaleId));
                cs.SetFloat(FlameHeatId, material.GetFloat(FlameHeatId));
                cs.SetFloat(EdgeHeatId, material.GetFloat(EdgeHeatId));
                cs.SetFloat(CoreDepthId, material.GetFloat(CoreDepthId));
                cs.SetFloat(RootsId, material.GetFloat(RootsId));
                cs.SetFloat(BeatGlowId, material.GetFloat(BeatGlowId));
                cs.SetFloat(BeatHeightId, material.GetFloat(BeatHeightId));
                cs.SetFloat(BeatHeatId, material.GetFloat(BeatHeatId));
                cs.SetFloat(BeatCoverId, material.GetFloat(BeatCoverId));
                cs.SetFloat(LickHeightId, material.GetFloat(LickHeightId));
                cs.SetFloat(LickDepthId, material.GetFloat(LickDepthId));
                cs.SetFloat(LickScaleId, material.GetFloat(LickScaleId));
                cs.SetFloat(LickLowId, material.GetFloat(LickLowId));
                cs.SetFloat(LickStrengthId, material.GetFloat(LickStrengthId));
                cs.SetFloat(LickGlowId, material.GetFloat(LickGlowId));
                cs.SetFloat(LickHeatId, material.GetFloat(LickHeatId));
                cs.SetFloat(LickStandingId, material.GetFloat(LickStandingId));
                cs.SetFloat(LickEdgeSharpnessId, material.GetFloat(LickEdgeSharpnessId));
                cs.SetFloat(LickDetailId, material.GetFloat(LickDetailId));
                cs.SetFloat(LickCurlId, material.GetFloat(LickCurlId));
                cs.SetFloat(LickRoughnessId, material.GetFloat(LickRoughnessId));
                cs.SetFloat(DoorSlopeId, material.GetFloat(DoorSlopeId));
                cs.SetFloat(GrateLevelId, material.GetFloat(GrateLevelId));
                cs.SetFloat(SwayId, material.GetFloat(SwayId));
                cs.SetFloat(BuoyancyId, material.GetFloat(BuoyancyId));
                cs.SetFloat(BaseHeightId, material.GetFloat(BaseHeightId));
                cs.SetFloat(SpotLowId, material.GetFloat(SpotLowId));
                cs.SetFloat(TipHeatId, material.GetFloat(TipHeatId));
                cs.SetFloat(GasFillId, material.GetFloat(GasFillId));
                cs.SetFloat(StretchFineId, material.GetFloat(StretchFineId));
                cs.SetFloat(CrinkleId, material.GetFloat(CrinkleId));
                cs.SetFloat(SparseId, material.GetFloat(SparseId));
                cs.SetFloat(DetailScaleId, material.GetFloat(DetailScaleId));
                cs.SetFloat(DetailErodeId, material.GetFloat(DetailErodeId));
                cs.SetFloat(DetailStreakId, material.GetFloat(DetailStreakId));
                cs.SetFloat(SideWidthId, material.GetFloat(SideWidthId));
                cs.SetFloat(SideSwirlId, material.GetFloat(SideSwirlId));
                cs.SetFloat(DetailFlowCarryId, material.GetFloat(DetailFlowCarryId));
                cs.SetFloat(EdgeMeanId, material.GetFloat(EdgeMeanId));
                cs.SetFloat(SmokeLocalId, material.GetFloat(SmokeLocalId));
                cs.SetFloat(DetailBlurId, material.GetFloat(DetailBlurId));
                cs.SetFloat(SmokePlumeId, material.GetFloat(SmokePlumeId));
                cs.SetFloat(SmokeStrideId, material.GetFloat(SmokeStrideId));
                lastSyncedConstantsVersion = constantsVersion;
            }

            // Per-frame dynamic uniforms (~28 values instead of 90+)
            cs.SetVector(BoxLightId, material.GetVector(BoxLightId));
            cs.SetVector(PulseHistoryId, material.GetVector(PulseHistoryId));
            cs.SetVector(FlowWeightsId, material.GetVector(FlowWeightsId));
            cs.SetVector(FlowLerpId, material.GetVector(FlowLerpId));
            cs.SetVector(SheetOffsetId, material.GetVector(SheetOffsetId));
            cs.SetVector(CurlOffsetId, material.GetVector(CurlOffsetId));
            var jetCount = material.GetFloat(JetCountId);
            cs.SetFloat(JetCountId, jetCount);
            if (jetCount > 0.5f)
            {
                cs.SetVectorArray(JetsId, jetPlaces);
                cs.SetVectorArray(JetWaysId, jetWays);
                cs.SetVector(JetShapeId, material.GetVector(JetShapeId));
                cs.SetVector(JetBendId, material.GetVector(JetBendId));
            }
            cs.SetFloat(StepsId, material.GetFloat(StepsId));
            cs.SetFloat(StepLengthId, material.GetFloat(StepLengthId));
            cs.SetFloat(DitherFrameId, material.GetFloat(DitherFrameId));
            cs.SetFloat(SmokeDensityId, material.GetFloat(SmokeDensityId));
            cs.SetFloat(WarpId, material.GetFloat(WarpId));
            cs.SetFloat(DebugId, material.GetFloat(DebugId));
            cs.SetFloat(SmokeClumpsId, material.GetFloat(SmokeClumpsId));
            cs.SetFloat(LickMotionId, material.GetFloat(LickMotionId));
            cs.SetFloat(PuffId, material.GetFloat(PuffId));
            cs.SetFloat(BaseGlowId, material.GetFloat(BaseGlowId));
            cs.SetFloat(BaseCokeId, material.GetFloat(BaseCokeId));
            cs.SetFloat(WhiteHeartId, material.GetFloat(WhiteHeartId));
            cs.SetFloat(SpotDimId, material.GetFloat(SpotDimId));
            cs.SetFloat(SpotGlareId, material.GetFloat(SpotGlareId));
            cs.SetFloat(SwayClockId, material.GetFloat(SwayClockId));
            cs.SetFloat(PuffClockId, material.GetFloat(PuffClockId));
            cs.SetFloat(LickOffsetId, material.GetFloat(LickOffsetId));
            cs.SetFloat(FlowCarryId, material.GetFloat(FlowCarryId));
            cs.SetFloat(TipWhipId, material.GetFloat(TipWhipId));
            cs.SetFloat(TipClockId, material.GetFloat(TipClockId));
            cs.SetFloat(PulseMeanId, material.GetFloat(PulseMeanId));
            cs.SetFloat(RootOffsetId, material.GetFloat(RootOffsetId));
            cs.SetFloat(LeanId, material.GetFloat(LeanId));
            cs.SetFloat(SmokeMeanId, material.GetFloat(SmokeMeanId));
            cs.SetFloat(CeilingId, material.GetFloat(CeilingId));

            lastSyncedVolume = this;
            lastSyncedShader = cs;
            lastSyncedFrame = frame;
        }
    }
}
