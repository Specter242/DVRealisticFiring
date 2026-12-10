using System.Collections.Generic;
using RealisticFiring.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// Adaptive variable-rate analytic compute raymarcher (and legacy half-res
    /// fallback) for FireboxVolume. At High/Medium/Low on Deferred non-VR
    /// cameras, marches the active firebox over its tight screen-space bounding
    /// rect in BeforeForwardAlpha (4x4 coarse + 2x2 flame-edge detail + exact
    /// 1x1 geometric depth-edge at >1440p; 2x2 interior + exact 1x1 depth-edge
    /// at <=1440p) and composites via premultiplied FireboxTileComposite.
    /// </summary>
    internal static class FireboxOffscreen
    {
        private static readonly int Low = Shader.PropertyToID("_FireLow");
        private static readonly int LowSize = Shader.PropertyToID("_FireLowSize");
        private static readonly int LowPass = Shader.PropertyToID("_FireLowPass");
        private static readonly int Ready = Shader.PropertyToID("_FireLowReady");
        private static readonly int UseLow = Shader.PropertyToID("_UseLow");
        private static readonly int UseFireTileId = Shader.PropertyToID("_UseFireTile");

        // Tiled compute output & composite globals
        private static readonly int TileTexId = Shader.PropertyToID("_FireTileTex");
        private static readonly int HalfTexId = Shader.PropertyToID("_FireHalfTex");
        private static readonly int EdgeFlagId = Shader.PropertyToID("_FireEdgeFlag");
        private static readonly int TileRectId = Shader.PropertyToID("_FireTileRect");
        private static readonly int TileOriginId = Shader.PropertyToID("_FireTileOrigin");
        private static readonly int HalfClampId = Shader.PropertyToID("_FireHalfClamp");
        private static readonly int HalfInvSizeId = Shader.PropertyToID("_FireHalfInvSize");
        private static readonly int TileReadyId = Shader.PropertyToID("_FireTileReady");
        private static readonly int TileFlipYId = Shader.PropertyToID("_FireTileFlipY");

        // Compute shader resource & scalar uniform IDs
        private static readonly int NoiseId = Shader.PropertyToID("_Noise");
        private static readonly int ZonesAId = Shader.PropertyToID("_ZonesA");
        private static readonly int ZonesBId = Shader.PropertyToID("_ZonesB");
        private static readonly int BedBakeAReadId = Shader.PropertyToID("_BedBakeARead");
        private static readonly int BedBakeBReadId = Shader.PropertyToID("_BedBakeBRead");
        private static readonly int BedBakeSpotReadId = Shader.PropertyToID("_BedBakeSpotRead");
        private static readonly int FlowBakeAReadId = Shader.PropertyToID("_FlowBakeARead");
        private static readonly int FlowBakeBReadId = Shader.PropertyToID("_FlowBakeBRead");
        private static readonly int SkipGridReadId = Shader.PropertyToID("_SkipGridRead");
        private static readonly int JetGridReadId = Shader.PropertyToID("_JetGridRead");
        private static readonly int JetConeReadId = Shader.PropertyToID("_JetConeRead");

        private static readonly int TileOutId = Shader.PropertyToID("_FireTileOut");
        private static readonly int HalfOutId = Shader.PropertyToID("_FireHalfOut");
        private static readonly int EdgeFlagOutId = Shader.PropertyToID("_FireEdgeFlagOut");
        private static readonly int EdgeFlagReadId = Shader.PropertyToID("_FireEdgeFlagRead");
        private static readonly int EdgeTileListRWId = Shader.PropertyToID("_FireEdgeTileListRW");
        private static readonly int EdgeTileListId = Shader.PropertyToID("_FireEdgeTileList");
        private static readonly int DetailTileListRWId = Shader.PropertyToID("_FireDetailTileListRW");
        private static readonly int DetailTileListId = Shader.PropertyToID("_FireDetailTileList");

        private static readonly int ScreenSizeId = Shader.PropertyToID("_FireScreenSize");
        private static readonly int ScreenWId = Shader.PropertyToID("_FireScreenW");
        private static readonly int ScreenHId = Shader.PropertyToID("_FireScreenH");
        private static readonly int RectWId = Shader.PropertyToID("_FireRectW");
        private static readonly int RectHId = Shader.PropertyToID("_FireRectH");
        private static readonly int HalfWId = Shader.PropertyToID("_FireHalfW");
        private static readonly int HalfHId = Shader.PropertyToID("_FireHalfH");
        private static readonly int TileOriginXId = Shader.PropertyToID("_FireTileOriginX");
        private static readonly int TileOriginYId = Shader.PropertyToID("_FireTileOriginY");
        private static readonly int MaxEdgeTilesId = Shader.PropertyToID("_FireMaxEdgeTiles");
        private static readonly int MaxDetailTilesId = Shader.PropertyToID("_FireMaxDetailTiles");
        private static readonly int ZBufferParamsId = Shader.PropertyToID("_FireZBufferParams");
        private static readonly int CameraPosId = Shader.PropertyToID("_FireCameraPos");
        private static readonly int RayOriginId = Shader.PropertyToID("_FireRayOrigin");
        private static readonly int RayRightId = Shader.PropertyToID("_FireRayRight");
        private static readonly int RayUpId = Shader.PropertyToID("_FireRayUp");
        private static readonly int WorldToObjectId = Shader.PropertyToID("_FireWorldToObject");
        private static readonly int HoleAcrossId = Shader.PropertyToID("_FireHoleAcross");
        private static readonly int HoleUpId = Shader.PropertyToID("_FireHoleUp");
        private static readonly int HolePlaneId = Shader.PropertyToID("_FireHolePlane");
        private static readonly int ContrastThreshId = Shader.PropertyToID("_FireContrastThresh");
        private static readonly int BehindThreshId = Shader.PropertyToID("_FireBehindThresh");
        private static readonly int StepScaleId = Shader.PropertyToID("_FireStepScale");

        private static readonly uint[] IndirectInit = { 0u, 1u, 1u, 0u, 1u, 1u };

        private const CameraEvent Before = CameraEvent.BeforeForwardAlpha;
        private const CameraEvent After = CameraEvent.AfterForwardAlpha;

        /// <summary>The test bed's choice: under 0 by the quality, 0 never, 1 always.</summary>
        internal static float Force = -1f;

        private sealed class Buffers
        {
            public CommandBuffer Before;
            public CommandBuffer After;
        }

        private static readonly List<FireboxVolume> Volumes = new List<FireboxVolume>();
        private static readonly Dictionary<Camera, Buffers> Attached = new Dictionary<Camera, Buffers>();
        private static readonly List<Camera> Gone = new List<Camera>();
        private static bool hooked;

        private static ComputeShader boundShader;
        private static int kVrs4Coarse = -1;
        private static int kVrs2Coarse = -1;
        private static int kEdge8x8 = -1;
        private static int kDetail16x16 = -1;
        private static ComputeBuffer edgeTileListBuffer;
        private static ComputeBuffer detailTileListBuffer;
        private static ComputeBuffer indirectArgsBuffer;
        private static int gpuEdgeCap;
        private static int gpuDetailCap;
        private static Mesh overlayQuad;
        private static Material overlayMaterial;
        private static GameObject overlayObject;
        private static MeshRenderer overlayRenderer;
#if !PUBLIC_RELEASE
        private static int lastRectW;
        private static int lastRectH;
        private static int lastTilesX;
        private static int lastTilesY;
        private static bool lastUseVrs4;
        private static readonly uint[] StatsReadback = new uint[6];

        /// <summary>Reads back GPU indirect tile counts on demand (debug/audit only, never per-frame).</summary>
        internal static string DescribeTileStats()
        {
            if (!AdaptiveDrawing || indirectArgsBuffer == null || !indirectArgsBuffer.IsValid())
                return "tiles off";
            indirectArgsBuffer.GetData(StatsReadback);
            var coarse = lastTilesX * lastTilesY;
            var maxEdge = coarse * (lastUseVrs4 ? 16 : 4);
            var maxDetail = coarse * 8;
            var edge = (int)StatsReadback[0];
            var detail = lastUseVrs4 ? (int)StatsReadback[3] : 0;
            return $"{(lastUseVrs4 ? "VRS4" : "VRS2")} rect {lastRectW}x{lastRectH} ({coarse} tiles; edge8x8 {edge}/{maxEdge} [{(maxEdge > 0 ? 100f * edge / maxEdge : 0f):F1}%], detailBatch {detail}/{maxDetail} [{(maxDetail > 0 ? 100f * detail / maxDetail : 0f):F1}%])";
        }
#endif

        /// <summary>Whether the last game camera drew a volume at legacy half resolution.</summary>
        internal static bool Drawing { get; private set; }

        /// <summary>Whether the last game camera drew a volume via adaptive analytic compute VRS.</summary>
        internal static bool AdaptiveDrawing { get; private set; }

        public static void Add(FireboxVolume volume)
        {
            if (!Volumes.Contains(volume))
                Volumes.Add(volume);
            if (hooked)
                return;
            hooked = true;
            Camera.onPreRender += PreRender;
        }

        public static void Remove(FireboxVolume volume)
        {
            Volumes.Remove(volume);
            if (Volumes.Count > 0 || !hooked)
                return;
            hooked = false;
            Camera.onPreRender -= PreRender;
            foreach (var pair in Attached)
                Detach(pair.Key, pair.Value);
            Attached.Clear();
            Shader.SetGlobalFloat(Ready, 0f);
            Shader.SetGlobalFloat(TileReadyId, 0f);
            ReleaseGpuBuffers();
        }

        private static void ReleaseGpuBuffers()
        {
            edgeTileListBuffer?.Release(); edgeTileListBuffer = null; gpuEdgeCap = 0;
            detailTileListBuffer?.Release(); detailTileListBuffer = null; gpuDetailCap = 0;
            indirectArgsBuffer?.Release(); indirectArgsBuffer = null;
            if (overlayObject != null) { Object.Destroy(overlayObject); overlayObject = null; overlayRenderer = null; }
            if (overlayMaterial != null) { Object.Destroy(overlayMaterial); overlayMaterial = null; }
            if (overlayQuad != null) { Object.Destroy(overlayQuad); overlayQuad = null; }
        }

        private static bool EnsureKernels()
        {
            var cs = PlumeAssets.FireboxVolumeGridShader;
            if (cs == null || PlumeAssets.FireboxTileCompositeMaterial == null)
                return false;
            if (boundShader != cs)
            {
                boundShader = cs;
                kVrs4Coarse = cs.HasKernel("MarchFireboxVRS4Coarse") ? cs.FindKernel("MarchFireboxVRS4Coarse") : -1;
                kVrs2Coarse = cs.HasKernel("MarchFireboxVRS2Coarse") ? cs.FindKernel("MarchFireboxVRS2Coarse") : -1;
                kEdge8x8 = cs.HasKernel("MarchFireboxVRS4Edge8x8") ? cs.FindKernel("MarchFireboxVRS4Edge8x8") : -1;
                kDetail16x16 = cs.HasKernel("MarchFireboxVRS4DetailBatch") ? cs.FindKernel("MarchFireboxVRS4DetailBatch") : -1;
            }
            return kVrs4Coarse >= 0 && kVrs2Coarse >= 0 && kEdge8x8 >= 0 && kDetail16x16 >= 0;
        }

        private static void EnsureIndirectBuffers(int maxEdgeTiles, int maxDetailTiles)
        {
            if (indirectArgsBuffer == null || !indirectArgsBuffer.IsValid())
            {
                indirectArgsBuffer = new ComputeBuffer(6, sizeof(uint), ComputeBufferType.IndirectArguments);
                indirectArgsBuffer.SetData(IndirectInit);
            }
            if (maxEdgeTiles > gpuEdgeCap || edgeTileListBuffer == null || !edgeTileListBuffer.IsValid())
            {
                edgeTileListBuffer?.Release();
                gpuEdgeCap = Mathf.Max(1024, maxEdgeTiles);
                edgeTileListBuffer = new ComputeBuffer(gpuEdgeCap, sizeof(uint), ComputeBufferType.Append);
            }
            if (maxDetailTiles > gpuDetailCap || detailTileListBuffer == null || !detailTileListBuffer.IsValid())
            {
                detailTileListBuffer?.Release();
                gpuDetailCap = Mathf.Max(512, maxDetailTiles);
                detailTileListBuffer = new ComputeBuffer(gpuDetailCap, sizeof(uint) * 9, ComputeBufferType.Append);
            }
        }

        private static Mesh OverlayQuad()
        {
            if (overlayQuad != null)
                return overlayQuad;
            overlayQuad = new Mesh
            {
                name = "RealisticFiringFireboxTileQuad",
                hideFlags = HideFlags.DontSave,
                vertices = new[]
                {
                    new Vector3(0f, 0f, 0f),
                    new Vector3(1f, 0f, 0f),
                    new Vector3(1f, 1f, 0f),
                    new Vector3(0f, 1f, 0f),
                },
                triangles = new[] { 0, 2, 1, 0, 3, 2 },
                bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f),
            };
            return overlayQuad;
        }

        private static Material OverlayMaterial()
        {
            if (overlayMaterial != null)
                return overlayMaterial;
            var source = PlumeAssets.FireboxTileCompositeMaterial;
            if (source == null)
                return null;
            overlayMaterial = new Material(source) { hideFlags = HideFlags.DontSave };
            return overlayMaterial;
        }

        private static void SyncOverlay(FireboxVolume volume, bool active)
        {
            if (!active || volume == null || volume.BoxTransform == null)
            {
                if (overlayObject != null)
                    overlayObject.SetActive(false);
                return;
            }
            if (overlayObject == null)
            {
                var mat = OverlayMaterial();
                if (mat == null)
                    return;
                overlayObject = new GameObject("Realistic Firing: tiled firebox volume") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(overlayObject);
                overlayObject.AddComponent<MeshFilter>().sharedMesh = OverlayQuad();
                overlayRenderer = overlayObject.AddComponent<MeshRenderer>();
                overlayRenderer.sharedMaterial = mat;
                overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
                overlayRenderer.receiveShadows = false;
                overlayRenderer.lightProbeUsage = LightProbeUsage.Off;
                overlayRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            overlayObject.SetActive(true);
            var vr = volume.VolumeRenderer;
            if (vr != null)
            {
                overlayObject.layer = vr.gameObject.layer;
                overlayRenderer.sortingLayerID = vr.sortingLayerID;
                overlayRenderer.sortingOrder = vr.sortingOrder;
            }
            if (volume.VolumeMaterial != null && overlayMaterial != null)
                overlayMaterial.renderQueue = volume.VolumeMaterial.renderQueue;
            overlayObject.transform.position = volume.BoxTransform.position;
        }

        // A camera whose scene depth the fire can be laid against.
        private static bool Fits(Camera camera) =>
            camera != null && camera.cameraType == CameraType.Game && camera.targetTexture == null
            && !camera.stereoEnabled && camera.actualRenderingPath == RenderingPath.DeferredShading;

        private static void PreRender(Camera camera)
        {
            Gone.Clear();
            foreach (var pair in Attached)
            {
                if (pair.Key == null)
                    Gone.Add(pair.Key);
            }
            foreach (var gone in Gone)
            {
                Release(Attached[gone]);
                Attached.Remove(gone);
            }
            var adaptive = false;
            var chosen = Fits(camera) ? Choose(camera, out adaptive) : null;
            for (var i = 0; i < Volumes.Count; i++)
            {
                var material = Volumes[i] != null ? Volumes[i].VolumeMaterial : null;
                if (material != null)
                {
                    material.SetFloat(UseLow, !adaptive && Volumes[i] == chosen ? 1f : 0f);
                    material.SetFloat(UseFireTileId, adaptive && Volumes[i] == chosen ? 1f : 0f);
                }
            }
            if (camera.cameraType == CameraType.Game)
            {
                Drawing = !adaptive && chosen != null;
                AdaptiveDrawing = adaptive && chosen != null;
                SyncOverlay(chosen, adaptive && chosen != null);
            }
            if (chosen == null)
            {
                if (Attached.TryGetValue(camera, out var stale))
                {
                    Detach(camera, stale);
                    Attached.Remove(camera);
                }
                return;
            }
            if (!Attached.TryGetValue(camera, out var buffers))
            {
                buffers = new Buffers
                {
                    Before = new CommandBuffer { name = "Realistic Firing: firebox volume prepass" },
                    After = new CommandBuffer { name = "Realistic Firing: firebox volume prepass, done" },
                };
                camera.AddCommandBuffer(Before, buffers.Before);
                camera.AddCommandBuffer(After, buffers.After);
                Attached.Add(camera, buffers);
            }
            if (adaptive)
                FillAdaptive(buffers, camera, chosen);
            else
                Fill(buffers, camera, chosen);
        }

        private static FireboxVolume Choose(Camera camera, out bool adaptive)
        {
            adaptive = false;
            var settings = Main.Settings;
            if (settings == null)
                return null;
            FireboxVolume nearest = null;
            var least = float.MaxValue;
            var eye = camera.transform.position;
            for (var i = 0; i < Volumes.Count; i++)
            {
                var volume = Volumes[i];
                var renderer = volume != null ? volume.VolumeRenderer : null;
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                    || renderer.forceRenderingOff
                    || (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0)
                    continue;
                var distance = Mathf.Sqrt(renderer.bounds.SqrDistance(eye));
                if (distance < least)
                {
                    least = distance;
                    nearest = volume;
                }
            }
            if (nearest == null)
                return null;
            if (Force > 0.5f)
                return nearest;
            if (nearest.UsingGrid && nearest.IsDoorOpen && SystemInfo.supportsComputeShaders && EnsureKernels())
            {
                adaptive = true;
                return nearest;
            }
            if (Force > -0.5f && Force < 0.5f)
                return null;
            return settings.FireboxQuality != FireboxQuality.High ? nearest : null;
        }

        private static void ComputeTileRect(Camera camera, FireboxVolume volume, int width, int height, int tilePx,
            out int originX, out int originY, out int tilesX, out int tilesY)
        {
            originX = 0;
            originY = 0;
            tilesX = (width + tilePx - 1) / tilePx;
            tilesY = (height + tilePx - 1) / tilePx;

            var box = volume.BoxTransform;
            if (box == null)
                return;

            var l2w = box.localToWorldMatrix;
            var vp = camera.projectionMatrix * camera.worldToCameraMatrix;
            float minU = 1f, minV = 1f, maxU = 0f, maxV = 0f;

            if (volume.UsingPortal && volume.PortalVertices != null)
            {
                var verts = volume.PortalVertices;
                for (var i = 0; i < verts.Length; i++)
                {
                    var w = l2w.MultiplyPoint3x4(verts[i]);
                    var c = vp * new Vector4(w.x, w.y, w.z, 1f);
                    if (c.w <= camera.nearClipPlane)
                        return;
                    var u = 0.5f * (c.x / c.w) + 0.5f;
                    var v = 0.5f * (c.y / c.w) + 0.5f;
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                }
            }
            else
            {
                for (var i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, ((i >> 2) & 1) - 0.5f);
                    var w = l2w.MultiplyPoint3x4(corner);
                    var c = vp * new Vector4(w.x, w.y, w.z, 1f);
                    if (c.w <= camera.nearClipPlane)
                        return;
                    var u = 0.5f * (c.x / c.w) + 0.5f;
                    var v = 0.5f * (c.y / c.w) + 0.5f;
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                }
            }

            if (maxU <= 0f || minU >= 1f || maxV <= 0f || minV >= 1f)
            {
                tilesX = 0;
                tilesY = 0;
                return;
            }

            var padPx = 8;
            var pxMinX = Mathf.Clamp(Mathf.FloorToInt(minU * width) - padPx, 0, width - 1);
            var pxMinY = Mathf.Clamp(Mathf.FloorToInt(minV * height) - padPx, 0, height - 1);
            var pxMaxX = Mathf.Clamp(Mathf.CeilToInt(maxU * width) + padPx, 0, width - 1);
            var pxMaxY = Mathf.Clamp(Mathf.CeilToInt(maxV * height) + padPx, 0, height - 1);

            originX = (pxMinX / tilePx) * tilePx;
            originY = (pxMinY / tilePx) * tilePx;
            var endTileX = Mathf.Min((width + tilePx - 1) / tilePx, (pxMaxX / tilePx) + 1);
            var endTileY = Mathf.Min((height + tilePx - 1) / tilePx, (pxMaxY / tilePx) + 1);
            tilesX = Mathf.Max(0, endTileX - (originX / tilePx));
            tilesY = Mathf.Max(0, endTileY - (originY / tilePx));
        }

        private static void BindVolumeTextures(CommandBuffer buf, ComputeShader cs, int kernel, FireboxVolume volume, Texture noise)
        {
            buf.SetComputeTextureParam(cs, kernel, NoiseId, noise);
            buf.SetComputeTextureParam(cs, kernel, ZonesAId, volume.ZonesATex);
            buf.SetComputeTextureParam(cs, kernel, ZonesBId, volume.ZonesBTex);
            buf.SetComputeTextureParam(cs, kernel, BedBakeAReadId, volume.BedBakeA);
            buf.SetComputeTextureParam(cs, kernel, BedBakeBReadId, volume.BedBakeB);
            buf.SetComputeTextureParam(cs, kernel, BedBakeSpotReadId, volume.BedBakeSpot);
            buf.SetComputeTextureParam(cs, kernel, FlowBakeAReadId, volume.FlowBakeA);
            buf.SetComputeTextureParam(cs, kernel, FlowBakeBReadId, volume.FlowBakeB);
            buf.SetComputeTextureParam(cs, kernel, SkipGridReadId, volume.SkipGrid);
            buf.SetComputeTextureParam(cs, kernel, JetGridReadId, volume.JetGrid);
            buf.SetComputeTextureParam(cs, kernel, JetConeReadId, volume.JetCone);
        }

        private static void FillAdaptive(Buffers buffers, Camera camera, FireboxVolume volume)
        {
            var buf = buffers.Before;
            buf.Clear();
            buffers.After.Clear();

            var cs = PlumeAssets.FireboxVolumeGridShader;
            var mat = OverlayMaterial();
            var box = volume.BoxTransform;
            var noise = volume.VolumeNoise;
            if (cs == null || mat == null || box == null || noise == null
                || volume.BedBakeA == null || volume.BedBakeB == null || volume.BedBakeSpot == null
                || volume.FlowBakeA == null || volume.FlowBakeB == null
                || volume.SkipGrid == null || volume.JetGrid == null || volume.JetCone == null)
            {
                buf.SetGlobalFloat(TileReadyId, 0f);
                return;
            }

            var width = Mathf.Max(1, camera.pixelWidth);
            var height = Mathf.Max(1, camera.pixelHeight);
            var pixels = width * height;
            var useVrs4 = FireboxVolume.UseVrs4 >= 1.5f || (FireboxVolume.UseVrs4 > 0.5f && pixels >= 1800000);
            var tilePx = useVrs4 ? 32 : 16;

            ComputeTileRect(camera, volume, width, height, tilePx, out var originX, out var originY, out var tilesX, out var tilesY);
            if (tilesX <= 0 || tilesY <= 0)
            {
                buf.SetGlobalFloat(TileReadyId, 0f);
                return;
            }

            // Tight rect-sized RTs cut VRAM/L2 bandwidth by 2x-6x on door & door-near views!
            var rectW = Mathf.Max(tilePx, tilesX * tilePx);
            var rectH = Mathf.Max(tilePx, tilesY * tilePx);
            var halfW = Mathf.Max(1, rectW >> 1);
            var halfH = Mathf.Max(1, rectH >> 1);

#if !PUBLIC_RELEASE
            lastRectW = rectW;
            lastRectH = rectH;
            lastTilesX = tilesX;
            lastTilesY = tilesY;
            lastUseVrs4 = useVrs4;
#endif

            var maxEdgeTiles = ((rectW + 7) >> 3) * ((rectH + 7) >> 3);
            var maxDetailTiles = tilesX * tilesY * 8;
            EnsureIndirectBuffers(maxEdgeTiles, maxDetailTiles);

            edgeTileListBuffer.SetCounterValue(0u);
            detailTileListBuffer.SetCounterValue(0u);

            // Sync volume parameters to compute shader (skips work when already synced this frame)
            FireColors.Publish();
            volume.SyncComputeUniforms(cs);

            var proj = camera.projectionMatrix;
            var invM00 = 1f / proj.m00;
            var invM11 = 1f / proj.m11;
            var eye = camera.transform.position;
            var camFwd = camera.transform.forward;
            var camRight = camera.transform.right;
            var camUp = camera.transform.up;
            var rayOrigin = camFwd + camRight * ((-1f + proj.m02) * invM00) + camUp * ((-1f + proj.m12) * invM11);
            var rayRight = camRight * (2f * invM00);
            var rayUp = camUp * (2f * invM11);

            var near = camera.nearClipPlane;
            var far = camera.farClipPlane;
            float zbX, zbY;
            if (SystemInfo.usesReversedZBuffer)
            {
                zbX = -1f + far / near;
                zbY = 1f;
            }
            else
            {
                zbX = 1f - far / near;
                zbY = far / near;
            }
            var zBufferParams = new Vector4(zbX, zbY, zbX / far, zbY / far);

            buf.SetComputeVectorParam(cs, ScreenSizeId, new Vector4(width, height, 1f / width, 1f / height));
            buf.SetComputeIntParam(cs, ScreenWId, width);
            buf.SetComputeIntParam(cs, ScreenHId, height);
            buf.SetComputeIntParam(cs, RectWId, rectW);
            buf.SetComputeIntParam(cs, RectHId, rectH);
            buf.SetComputeIntParam(cs, HalfWId, halfW);
            buf.SetComputeIntParam(cs, HalfHId, halfH);
            buf.SetComputeIntParam(cs, TileOriginXId, originX);
            buf.SetComputeIntParam(cs, TileOriginYId, originY);
            buf.SetComputeIntParam(cs, MaxEdgeTilesId, maxEdgeTiles);
            buf.SetComputeIntParam(cs, MaxDetailTilesId, maxDetailTiles);
            buf.SetComputeVectorParam(cs, ZBufferParamsId, zBufferParams);
            buf.SetComputeVectorParam(cs, CameraPosId, new Vector4(eye.x, eye.y, eye.z, 0f));
            buf.SetComputeVectorParam(cs, RayOriginId, new Vector4(rayOrigin.x, rayOrigin.y, rayOrigin.z, 0f));
            buf.SetComputeVectorParam(cs, RayRightId, new Vector4(rayRight.x, rayRight.y, rayRight.z, 0f));
            buf.SetComputeVectorParam(cs, RayUpId, new Vector4(rayUp.x, rayUp.y, rayUp.z, 0f));
            buf.SetComputeMatrixParam(cs, WorldToObjectId, box.worldToLocalMatrix);
            buf.SetComputeVectorParam(cs, HoleAcrossId, volume.HoleAcross);
            buf.SetComputeVectorParam(cs, HoleUpId, volume.HoleUp);
            buf.SetComputeVectorParam(cs, HolePlaneId, volume.ActiveHolePlane);
            buf.SetComputeFloatParam(cs, ContrastThreshId, Mathf.Clamp(FireboxVolume.ContrastThresh, 0.01f, 0.5f));
            buf.SetComputeFloatParam(cs, BehindThreshId, Mathf.Clamp(FireboxVolume.BehindThresh, 0.005f, 0.25f));
            var stepScale = pixels > 3800000 ? Mathf.Clamp(FireboxVolume.AdaptiveStepScale, 0.5f, 2.5f) : 1f;
            buf.SetComputeFloatParam(cs, StepScaleId, stepScale);

            var fullDesc = new RenderTextureDescriptor(rectW, rectH, RenderTextureFormat.ARGBHalf, 0)
            {
                enableRandomWrite = true,
                sRGB = false,
                msaaSamples = 1,
                useMipMap = false,
            };
            var halfDesc = new RenderTextureDescriptor(halfW, halfH, RenderTextureFormat.ARGBHalf, 0)
            {
                enableRandomWrite = true,
                sRGB = false,
                msaaSamples = 1,
                useMipMap = false,
            };
            var flagDesc = new RenderTextureDescriptor(halfW, halfH, RenderTextureFormat.R8, 0)
            {
                enableRandomWrite = true,
                sRGB = false,
                msaaSamples = 1,
                useMipMap = false,
            };
            buf.GetTemporaryRT(TileTexId, fullDesc, FilterMode.Point);
            buf.GetTemporaryRT(HalfTexId, halfDesc, FilterMode.Bilinear);
            buf.GetTemporaryRT(EdgeFlagId, flagDesc, FilterMode.Bilinear);

            // Pass 1: Coarse interior + dual-depth edge & perceptual flame-contrast classification
            var kCoarse = useVrs4 ? kVrs4Coarse : kVrs2Coarse;
            BindVolumeTextures(buf, cs, kCoarse, volume, noise);
            buf.SetComputeTextureParam(cs, kCoarse, HalfOutId, HalfTexId);
            buf.SetComputeTextureParam(cs, kCoarse, EdgeFlagOutId, EdgeFlagId);
            buf.SetComputeBufferParam(cs, kCoarse, EdgeTileListRWId, edgeTileListBuffer);
            if (useVrs4)
                buf.SetComputeBufferParam(cs, kCoarse, DetailTileListRWId, detailTileListBuffer);
            buf.DispatchCompute(cs, kCoarse, tilesX, tilesY, 1);

            buf.CopyCounterValue(edgeTileListBuffer, indirectArgsBuffer, 0u);
            if (useVrs4)
                buf.CopyCounterValue(detailTileListBuffer, indirectArgsBuffer, 12u);

            // Pass 2: Indirect lockstep 8x8 exact 1x1 depth-edge shading
            BindVolumeTextures(buf, cs, kEdge8x8, volume, noise);
            buf.SetComputeBufferParam(cs, kEdge8x8, EdgeTileListId, edgeTileListBuffer);
            buf.SetComputeTextureParam(cs, kEdge8x8, TileOutId, TileTexId);
            buf.DispatchCompute(cs, kEdge8x8, indirectArgsBuffer, 0u);

            // Pass 3 (VRS4): Indirect lockstep 16x16 selective 2x2 flame-edge refinement
            if (useVrs4)
            {
                BindVolumeTextures(buf, cs, kDetail16x16, volume, noise);
                buf.SetComputeBufferParam(cs, kDetail16x16, DetailTileListId, detailTileListBuffer);
                buf.SetComputeTextureParam(cs, kDetail16x16, EdgeFlagReadId, EdgeFlagId);
                buf.SetComputeTextureParam(cs, kDetail16x16, HalfOutId, HalfTexId);
                buf.DispatchCompute(cs, kDetail16x16, indirectArgsBuffer, 12u);
            }

            // Pass 4: Tight screen-space premultiplied composite directly into CameraTarget
            var validW = Mathf.Min(rectW, width - originX);
            var validH = Mathf.Min(rectH, height - originY);
            var qMaxX = Mathf.Min(halfW - 1, Mathf.Max(0, ((validW + 1) >> 1) - 1));
            var qMaxY = Mathf.Min(halfH - 1, Mathf.Max(0, ((validH + 1) >> 1) - 1));

            var minU = (float)originX / width;
            var minV = (float)originY / height;
            var maxU = Mathf.Min(1f, (float)(originX + rectW) / width);
            var maxV = Mathf.Min(1f, (float)(originY + rectH) / height);

            buf.SetGlobalVector(TileRectId, new Vector4(minU, minV, maxU, maxV));
            buf.SetGlobalVector(TileOriginId, new Vector4(originX, originY, rectW - 1, rectH - 1));
            buf.SetGlobalVector(HalfClampId, new Vector4(
                0.5f / halfW, 0.5f / halfH,
                (qMaxX + 0.5f) / halfW, (qMaxY + 0.5f) / halfH));
            buf.SetGlobalVector(HalfInvSizeId, new Vector4(0.5f / halfW, 0.5f / halfH, 0f, 0f));
            buf.SetGlobalFloat(TileFlipYId, SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            buf.SetGlobalFloat(TileReadyId, 1f);

            buffers.After.SetGlobalFloat(TileReadyId, 0f);
            buffers.After.ReleaseTemporaryRT(TileTexId);
            buffers.After.ReleaseTemporaryRT(HalfTexId);
            buffers.After.ReleaseTemporaryRT(EdgeFlagId);
        }

        private static void Fill(Buffers buffers, Camera camera, FireboxVolume volume)
        {
            var buffer = buffers.Before;
            buffer.Clear();
            buffers.After.Clear();
            var halfWidth = Mathf.Max(1, (camera.pixelWidth + 1) / 2);
            var halfHeight = Mathf.Max(1, (camera.pixelHeight + 1) / 2);
            buffer.SetGlobalVector(LowSize, new Vector4(halfWidth, halfHeight, 1f / halfWidth, 1f / halfHeight));
            buffer.GetTemporaryRT(Low, halfWidth, halfHeight, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
            buffer.SetRenderTarget(Low);
            buffer.ClearRenderTarget(false, true, new Color(0f, 0f, 0f, 1f));
            buffer.SetGlobalFloat(LowPass, 1f);
            buffer.DrawRenderer(volume.VolumeRenderer, volume.VolumeMaterial, 0, 0);
            buffer.SetGlobalFloat(LowPass, 0f);
            buffer.SetGlobalFloat(Ready, 1f);
            buffer.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);

            buffers.After.SetGlobalFloat(Ready, 0f);
            buffers.After.ReleaseTemporaryRT(Low);
        }

        private static void Detach(Camera camera, Buffers buffers)
        {
            if (camera != null)
            {
                camera.RemoveCommandBuffer(Before, buffers.Before);
                camera.RemoveCommandBuffer(After, buffers.After);
            }
            Release(buffers);
        }

        private static void Release(Buffers buffers)
        {
            buffers.Before.Release();
            buffers.After.Release();
        }
    }
}
