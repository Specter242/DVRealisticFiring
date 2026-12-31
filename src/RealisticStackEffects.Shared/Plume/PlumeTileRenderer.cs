using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RealisticStackEffects.Core;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RealisticStackEffects
{
    /// <summary>
    /// Front-to-back tiled compute renderer for rolling six-way chimney smoke,
    /// sooty core, and engine vents (<c>PlumeTile.compute</c>). Replaces Unity's
    /// back-to-front square-quad rasterization on deferred DX11/SM5.0 cameras
    /// outside VR, preserving full native screen resolution with zero depth
    /// fetches during compositing and per-frame tight 8-direction convex hull
    /// rejection.
    /// </summary>
    internal static class PlumeTileRenderer
    {
        private const int MaxParticles = 4096;
        private const int HullFrames = 512 + 64;
        private const float BehindStack = 0.2f;
        private const CameraEvent Before = CameraEvent.BeforeForwardAlpha;
        private const CameraEvent After = CameraEvent.AfterForwardAlpha;

        [StructLayout(LayoutKind.Sequential)]
        private struct RawParticle
        {
            public Vector4 PosSize;
            public Vector4 Color;
            public Vector4 Custom1;
            public Vector4 Custom2;
            public uint DstSortedIndex;
            public uint Pad1;
            public uint Pad2;
            public uint Pad3;
        }

        private struct PlumeSlice
        {
            public ChimneyPlume Plume;
            public int Start;
            public int Count;
        }

        private sealed class CameraBuffers
        {
            public CommandBuffer Before;
            public CommandBuffer After;
        }

        private static readonly Dictionary<Camera, CameraBuffers> Attached = new Dictionary<Camera, CameraBuffers>();
        private static readonly List<Camera> Gone = new List<Camera>();
        private static readonly List<PlumeSlice> Slices = new List<PlumeSlice>();
        private static readonly Color[] AmbientSamples = new Color[2];
        private static readonly Vector3[] AmbientDirs = { Vector3.up, Vector3.down };

        private static RawParticle[] rawParticles = new RawParticle[2048];
        private static uint[] sortKeys = new uint[2048];
        private static uint[] sortKeysTmp = new uint[2048];
        private static int[] sortIndices = new int[2048];
        private static int[] sortIndicesTmp = new int[2048];
        private static readonly int[] RadixCounts = new int[256];
        private static ParticleSystem.Particle[] tempParticles = new ParticleSystem.Particle[2048];

        private static readonly float[] ByteToLinear = BuildByteToLinear();
        private static readonly float[] ByteToFloat = BuildByteToFloat();

        private static float[] BuildByteToLinear()
        {
            var lut = new float[256];
            for (var i = 0; i < 256; i++)
                lut[i] = Mathf.GammaToLinearSpace(i * (1f / 255f));
            return lut;
        }

        private static float[] BuildByteToFloat()
        {
            var lut = new float[256];
            for (var i = 0; i < 256; i++)
                lut[i] = i * (1f / 255f);
            return lut;
        }

        private const int RawRingCount = 3;
        private static readonly ComputeBuffer[] RawRing = new ComputeBuffer[RawRingCount];
        private static int rawRingIdx;
        private static ComputeBuffer boundsBuffer;
        private static ComputeBuffer cullBuffer;
        private static ComputeBuffer shadeBuffer;
        private static ComputeBuffer coarseMaskBuffer;
        private static ComputeBuffer hullBuffer;
        private static ComputeBuffer indirectArgsBuffer;
        private static ComputeBuffer edgeTileListBuffer;
        private static ComputeBuffer detailTileListBuffer;
        private static Texture3D dummyVolume;
        private static int gpuParticleCapacity;
        private static int gpuMaskCapacity;
        private static int gpuEdgeTileCapacity;
        private static int gpuDetailTileCapacity;

        private static Mesh unitQuad;
        private static GameObject overlay;
        private static Material overlayMaterial;
        private static bool hooked;
        private static bool loggedOnce;
        private static int decidedFrame = -1;

        private static ComputeShader boundShader;
        private static bool shaderFailed;
        private static int kPrepare, kBin, kShade, kShadeVrs, kShadeVrs4Coarse, kShadeVrs4Edge, kShadeVrs4Detail;
        private static readonly uint[] IndirectInit = { 0u, 1u, 1u, 0u, 1u, 1u };
#if !PUBLIC_RELEASE
        private static int lastCoarseTiles;

        internal static void DebugReadIndirectCounts(out uint edgeTiles, out uint detailTiles, out int coarseTiles)
        {
            edgeTiles = 0u;
            detailTiles = 0u;
            coarseTiles = lastCoarseTiles;
            if (indirectArgsBuffer != null && indirectArgsBuffer.IsValid())
            {
                var tmp = new uint[6];
                indirectArgsBuffer.GetData(tmp);
                edgeTiles = tmp[0];
                detailTiles = tmp[3];
            }
        }
#endif

        // Shader property IDs
        private static readonly int IdViewProj = Shader.PropertyToID("gViewProj");
        private static readonly int IdCameraPos = Shader.PropertyToID("gCameraPos");
        private static readonly int IdCameraUp = Shader.PropertyToID("gCameraUp");
        private static readonly int IdCameraForward = Shader.PropertyToID("gCameraForward");
        private static readonly int IdScreenSize = Shader.PropertyToID("gScreenSize");
        private static readonly int IdZBufferParams = Shader.PropertyToID("gZBufferParams");
        private static readonly int IdRayOrigin = Shader.PropertyToID("gRayOrigin");
        private static readonly int IdRayRight = Shader.PropertyToID("gRayRight");
        private static readonly int IdRayUp = Shader.PropertyToID("gRayUp");

        private static readonly int IdToSun = Shader.PropertyToID("gToSun");
        private static readonly int IdSunColor = Shader.PropertyToID("gSunColor");
        private static readonly int IdScatteredColor = Shader.PropertyToID("gScatteredColor");
        private static readonly int IdSkyAbove = Shader.PropertyToID("gSkyAbove");
        private static readonly int IdSkyBelow = Shader.PropertyToID("gSkyBelow");
        private static readonly int IdFogColor = Shader.PropertyToID("gFogColor");
        private static readonly int IdFogParams = Shader.PropertyToID("gFogParams");

        private static readonly int IdLookA = Shader.PropertyToID("gLookA");
        private static readonly int IdLookB = Shader.PropertyToID("gLookB");
        private static readonly int IdLookC = Shader.PropertyToID("gLookC");
        private static readonly int IdLookD = Shader.PropertyToID("gLookD");
        private static readonly int IdLookE = Shader.PropertyToID("gLookE");
        private static readonly int IdLookF = Shader.PropertyToID("gLookF");
        private static readonly int IdLookG = Shader.PropertyToID("gLookG");
        private static readonly int IdLookH = Shader.PropertyToID("gLookH");
        private static readonly int IdLookI = Shader.PropertyToID("gLookI");

        private static readonly int IdRawOffset = Shader.PropertyToID("gRawOffset");
        private static readonly int IdRawCount = Shader.PropertyToID("gRawCount");
        private static readonly int IdPuffAgeScale = Shader.PropertyToID("gPuffAgeScale");
        private static readonly int IdLocalStrength = Shader.PropertyToID("_PlumeLocalStrength");
        private static readonly int IdLocalPlaces = Shader.PropertyToID("_PlumeLocalPlaces");
        private static readonly int IdLocalColors = Shader.PropertyToID("_PlumeLocalColors");
        private static readonly int IdVolumeStrength = Shader.PropertyToID("gVolumeStrength");
        private static readonly int IdVolumeBlend = Shader.PropertyToID("gVolumeBlend");
        private static readonly int IdVolumeMap = Shader.PropertyToID("gVolumeMap");
        private static readonly int IdVolumePrevMap = Shader.PropertyToID("gVolumePrevMap");
        private static readonly int IdVolumeToWorld = Shader.PropertyToID("gVolumeToWorld");

        private static readonly int IdTotalParticles = Shader.PropertyToID("gTotalParticles");
        private static readonly int IdCoarseWidth = Shader.PropertyToID("gCoarseWidth");
        private static readonly int IdCoarseHeight = Shader.PropertyToID("gCoarseHeight");
        private static readonly int IdWordCount = Shader.PropertyToID("gWordCount");
        private static readonly int IdWordStride = Shader.PropertyToID("gWordStride");
        private static readonly int IdTileOriginX = Shader.PropertyToID("gTileOriginX");
        private static readonly int IdTileOriginY = Shader.PropertyToID("gTileOriginY");

        private static readonly int IdRawParticles = Shader.PropertyToID("gRawParticles");
        private static readonly int IdHullLut = Shader.PropertyToID("gHullLut");
        private static readonly int IdBoundsRW = Shader.PropertyToID("gBoundsRW");
        private static readonly int IdBounds = Shader.PropertyToID("gBounds");
        private static readonly int IdCullRW = Shader.PropertyToID("gCullRW");
        private static readonly int IdCull = Shader.PropertyToID("gCull");
        private static readonly int IdShadeRW = Shader.PropertyToID("gShadeRW");
        private static readonly int IdShade = Shader.PropertyToID("gShade");
        private static readonly int IdCoarseMaskRW = Shader.PropertyToID("gCoarseMaskRW");
        private static readonly int IdCoarseMask = Shader.PropertyToID("gCoarseMask");
        private static readonly int IdEdgeTileListRW = Shader.PropertyToID("gEdgeTileListRW");
        private static readonly int IdEdgeTileList = Shader.PropertyToID("gEdgeTileList");
        private static readonly int IdDetailTileListRW = Shader.PropertyToID("gDetailTileListRW");
        private static readonly int IdDetailTileList = Shader.PropertyToID("gDetailTileList");
        private static readonly int IdVolumeTex = Shader.PropertyToID("gVolumeTex");
        private static readonly int IdVolumePrev = Shader.PropertyToID("gVolumePrev");
        private static readonly int IdLightA = Shader.PropertyToID("gLightA");
        private static readonly int IdLightB = Shader.PropertyToID("gLightB");
        private static readonly int IdWispTex = Shader.PropertyToID("gWispTex");
        private static readonly int IdOutput = Shader.PropertyToID("gOutput");
        private static readonly int IdOutputHalf = Shader.PropertyToID("gOutputHalf");
        private static readonly int IdEdgeFlag = Shader.PropertyToID("gEdgeFlag");

        private static readonly int IdTileTex = Shader.PropertyToID("_PlumeTileTex");
        private static readonly int IdHalfTex = Shader.PropertyToID("_PlumeHalfTex");
        private static readonly int IdEdgeFlagTex = Shader.PropertyToID("_PlumeEdgeFlag");
        private static readonly int IdTileRect = Shader.PropertyToID("_PlumeTileRect");
        private static readonly int IdHalfClamp = Shader.PropertyToID("_PlumeHalfClamp");
        private static readonly int IdHalfInvSize = Shader.PropertyToID("_PlumeHalfInvSize");
        private static readonly int IdTileReady = Shader.PropertyToID("_PlumeTileReady");
        private static readonly int IdTileFlipY = Shader.PropertyToID("_PlumeTileFlipY");
        private static readonly int IdTileVrs = Shader.PropertyToID("_PlumeTileVrs");

        // Cached material property IDs (avoids per-frame string hashing)
        private static readonly int MatLightA = Shader.PropertyToID("_LightA");
        private static readonly int MatLightB = Shader.PropertyToID("_LightB");
        private static readonly int MatWispTex = Shader.PropertyToID("_WispTex");
        private static readonly int MatSkyStrength = Shader.PropertyToID("_SkyStrength");
        private static readonly int MatSunStrength = Shader.PropertyToID("_SunStrength");
        private static readonly int MatMaxLight = Shader.PropertyToID("_MaxLight");
        private static readonly int MatGrey = Shader.PropertyToID("_Grey");
        private static readonly int MatInvFade = Shader.PropertyToID("_InvFade");
        private static readonly int MatWispAgeFrom = Shader.PropertyToID("_WispAgeFrom");
        private static readonly int MatWispAgeTo = Shader.PropertyToID("_WispAgeTo");
        private static readonly int MatThinWispAgeFrom = Shader.PropertyToID("_ThinWispAgeFrom");
        private static readonly int MatThinWispAgeTo = Shader.PropertyToID("_ThinWispAgeTo");
        private static readonly int MatWispReach = Shader.PropertyToID("_WispReach");
        private static readonly int MatSixColumns = Shader.PropertyToID("_SixColumns");
        private static readonly int MatSixRows = Shader.PropertyToID("_SixRows");
        private static readonly int MatSixFrames = Shader.PropertyToID("_SixFrames");
        private static readonly int MatWisps = Shader.PropertyToID("_Wisps");

        /// <summary>Whether the compute-shader tiled plume renderer is active this frame.</summary>
        public static bool Active { get; private set; }

        public static void Decide()
        {
            if (decidedFrame == Time.frameCount)
                return;
            decidedFrame = Time.frameCount;
            DecideNow(Viewer());
        }

        private static void DecideNow(Camera viewer)
        {
            var look = PlumeCurrent.Look;
            var want = !shaderFailed
                       && SystemInfo.supportsComputeShaders
                       && StackHost.Settings != null
                       && StackHost.Settings.HalfResolutionAllowed
                       && StackHost.Assets != null
                       && StackHost.Assets.PlumeTileShader != null
                       && StackHost.Assets.PlumeTileCompositeMaterial != null
                       && look.TileRender > 0.5f
                       && look.HidePlume <= 0f
                       && look.Upright > 0.5f
                       && look.WispBaked > 0.5f
                       && look.WispPuffLit > 0.5f
                       && look.WispTurn > 0.5f
                       && look.DebugAlpha == 0f
                       && Fits(viewer);

            if (want && !EnsureKernels(StackHost.Assets.PlumeTileShader))
                want = false;

            if (want)
            {
                var anyEligible = false;
                var plumes = ChimneyPlume.Plumes;
                for (var i = 0; i < plumes.Count; i++)
                {
                    if (plumes[i] != null && plumes[i].CanTileRender)
                    {
                        anyEligible = true;
                        break;
                    }
                }
                if (!anyEligible)
                    want = false;
            }

            if (want != Active)
            {
                Active = want;
                if (!loggedOnce && want)
                {
                    loggedOnce = true;
                    StackHost.Mod?.Logger.Log("Chimney smoke: compute-shader front-to-back tiled renderer active");
                }
                if (!want)
                    DetachAll();
            }

            // Clean up destroyed cameras
            Gone.Clear();
            foreach (var pair in Attached)
            {
                if (pair.Key == null)
                    Gone.Add(pair.Key);
            }
            for (var i = 0; i < Gone.Count; i++)
            {
                Release(Attached[Gone[i]]);
                Attached.Remove(Gone[i]);
            }

            var all = ChimneyPlume.Plumes;
            for (var i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p != null && p.CanTileRender)
                    p.SetTileHidden(Active);
            }

            PlaceOverlay(Active, viewer);

            if (Active && !hooked)
            {
                hooked = true;
                Camera.onPreCull += BeforeCull;
                Camera.onPreRender += PreRender;
                Application.quitting += ReleaseGpuResources;
            }
        }

        internal static void SortForCamera(Camera camera)
        {
            DecideNow(camera);
            if (Active && Fits(camera))
                PlaceOverlay(true, camera);
        }

        private static void BeforeCull(Camera camera)
        {
            if (Active && Fits(camera))
                PlaceOverlay(true, camera);
        }

        private static Camera Viewer() => PlayerManager.ActiveCamera != null ? PlayerManager.ActiveCamera : Camera.main;

        private static bool Fits(Camera camera) =>
            camera != null
            && camera.cameraType == CameraType.Game
            && !camera.stereoEnabled
            && camera.actualRenderingPath == RenderingPath.DeferredShading
#if PUBLIC_RELEASE
            && camera.targetTexture == null;
#else
            && (camera.targetTexture == null || camera.name == "RFSAShotCam");
#endif

        private static void PlaceOverlay(bool drawing, Camera viewer)
        {
            ParticleSystemRenderer cloud = null;
            var nearest = float.MaxValue;
            Vector3 stack = default;
            if (drawing && viewer != null)
            {
                var eye = viewer.transform.position;
                var plumes = ChimneyPlume.Plumes;
                for (var i = 0; i < plumes.Count; i++)
                {
                    var plume = plumes[i];
                    if (plume == null || !plume.CanTileRender)
                        continue;
                    var cr = plume.CloudRenderer;
                    if (cr == null)
                        continue;
                    var dist = Vector3.Distance(eye, plume.StackTop);
                    if (dist < nearest)
                    {
                        nearest = dist;
                        cloud = cr;
                        stack = plume.StackTop;
                    }
                }
            }
            if (cloud == null)
            {
                if (overlay != null)
                    overlay.SetActive(false);
                return;
            }
            if (overlay == null)
            {
                overlay = new GameObject("Realistic Firing: tiled chimney smoke") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(overlay);
                overlay.AddComponent<MeshFilter>().sharedMesh = UnitQuad();
                overlayMaterial = new Material(StackHost.Assets.PlumeTileCompositeMaterial) { hideFlags = HideFlags.DontSave };
                var made = overlay.AddComponent<MeshRenderer>();
                made.sharedMaterial = overlayMaterial;
                made.shadowCastingMode = ShadowCastingMode.Off;
                made.receiveShadows = false;
                made.lightProbeUsage = LightProbeUsage.Off;
                made.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            overlay.SetActive(true);
            overlay.layer = cloud.gameObject.layer;
            var away = (stack - viewer.transform.position).normalized;
            var sortingDistance = Vector3.Distance(viewer.transform.position, stack) + cloud.sortingFudge;
            overlay.transform.position = PlumeCurrent.Look.MatchSteamOrder > 0.5f
                ? viewer.transform.position + away * Mathf.Max(0.01f, sortingDistance)
                : stack + away * BehindStack;
            var renderer = overlay.GetComponent<MeshRenderer>();
            renderer.sortingLayerID = cloud.sortingLayerID;
            renderer.sortingOrder = cloud.sortingOrder;
            if (cloud.sharedMaterial != null)
                overlayMaterial.renderQueue = cloud.sharedMaterial.renderQueue;
        }

        private static void PreRender(Camera camera)
        {
            if (!Fits(camera))
            {
                if (Attached.TryGetValue(camera, out var stale))
                {
                    Detach(camera, stale);
                    Attached.Remove(camera);
                }
                return;
            }
            DecideNow(camera);
            if (!Active)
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
                buffers = new CameraBuffers
                {
                    Before = new CommandBuffer { name = "Realistic Firing: tiled chimney smoke" },
                    After = new CommandBuffer { name = "Realistic Firing: tiled chimney smoke, release" },
                };
                camera.AddCommandBuffer(Before, buffers.Before);
                camera.AddCommandBuffer(After, buffers.After);
                Attached.Add(camera, buffers);
            }
            var start = StackHost.CameraTimed != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
            Fill(buffers, camera);
            StackHost.CameraTimed?.Invoke(start);
        }

        private static bool EnsureKernels(ComputeShader cs)
        {
            if (boundShader == cs)
                return !shaderFailed;
            boundShader = cs;
            try
            {
                kPrepare = cs.FindKernel("PrepareParticles");
                kBin = cs.FindKernel("BinCoarse");
                kShade = cs.FindKernel("ShadeTiles");
                kShadeVrs = cs.FindKernel("ShadeTilesVRS");
                kShadeVrs4Coarse = cs.FindKernel("ShadeVRS4Coarse");
                kShadeVrs4Edge = cs.FindKernel("ShadeVRS4Edge8x8");
                kShadeVrs4Detail = cs.FindKernel("ShadeVRS4Detail16x16");
                shaderFailed = false;
                return true;
            }
            catch (Exception e)
            {
                shaderFailed = true;
                StackHost.Mod?.Logger.Warning($"Chimney smoke tiled compute renderer unavailable ({e.Message}); using rasterizer fallback");
                return false;
            }
        }

        private static void EnsureHullBuffer()
        {
            if (hullBuffer != null && hullBuffer.IsValid())
                return;
            var floats = new float[HullFrames * 8];
            var asset = StackHost.Assets.PlumeHullAsset;
            if (asset != null && asset.bytes != null && asset.bytes.Length == floats.Length * sizeof(float))
            {
                Buffer.BlockCopy(asset.bytes, 0, floats, 0, asset.bytes.Length);
            }
            else
            {
                // Conservative fallback if asset is absent
                for (var i = 0; i < HullFrames; i++)
                {
                    var b = i * 8;
                    var lim = i < 512 ? 0.795f : 1f;
                    floats[b + 0] = -lim; floats[b + 1] = lim; floats[b + 2] = -lim; floats[b + 3] = lim;
                    floats[b + 4] = -lim * 1.42f; floats[b + 5] = lim * 1.42f; floats[b + 6] = -lim * 1.42f; floats[b + 7] = lim * 1.42f;
                }
            }
            hullBuffer = new ComputeBuffer(HullFrames * 2, 16);
            hullBuffer.SetData(floats);
        }

        private static void EnsureParticleBuffers(int needed)
        {
            var cap = Mathf.Max(256, Mathf.NextPowerOfTwo(needed));
            if (cap <= gpuParticleCapacity
                && RawRing[0] != null && RawRing[0].IsValid()
                && boundsBuffer != null && boundsBuffer.IsValid()
                && cullBuffer != null && cullBuffer.IsValid()
                && shadeBuffer != null && shadeBuffer.IsValid())
                return;
            for (var r = 0; r < RawRingCount; r++)
            {
                RawRing[r]?.Release();
                RawRing[r] = new ComputeBuffer(cap, 80);
            }
            boundsBuffer?.Release();
            cullBuffer?.Release();
            shadeBuffer?.Release();
            gpuParticleCapacity = cap;
            boundsBuffer = new ComputeBuffer(cap, 32);
            cullBuffer = new ComputeBuffer(cap, 48);
            shadeBuffer = new ComputeBuffer(cap, 192);
        }

        private static void EnsureMaskBuffer(int neededUints)
        {
            var cap = Mathf.Max(1024, Mathf.NextPowerOfTwo(neededUints));
            if (cap <= gpuMaskCapacity && coarseMaskBuffer != null && coarseMaskBuffer.IsValid())
                return;
            coarseMaskBuffer?.Release();
            gpuMaskCapacity = cap;
            coarseMaskBuffer = new ComputeBuffer(cap, sizeof(uint));
        }

        private static void EnsureIndirectBuffers(int maxEdgeTiles, int maxDetailTiles)
        {
            if (indirectArgsBuffer == null || !indirectArgsBuffer.IsValid())
            {
                indirectArgsBuffer = new ComputeBuffer(6, sizeof(uint), ComputeBufferType.IndirectArguments);
                indirectArgsBuffer.SetData(IndirectInit);
            }
            if (maxEdgeTiles > gpuEdgeTileCapacity || edgeTileListBuffer == null || !edgeTileListBuffer.IsValid())
            {
                edgeTileListBuffer?.Release();
                gpuEdgeTileCapacity = Mathf.Max(1024, maxEdgeTiles);
                edgeTileListBuffer = new ComputeBuffer(gpuEdgeTileCapacity, sizeof(uint), ComputeBufferType.Append);
            }
            if (maxDetailTiles > gpuDetailTileCapacity || detailTileListBuffer == null || !detailTileListBuffer.IsValid())
            {
                detailTileListBuffer?.Release();
                gpuDetailTileCapacity = Mathf.Max(256, maxDetailTiles);
                detailTileListBuffer = new ComputeBuffer(gpuDetailTileCapacity, sizeof(uint) * 2, ComputeBufferType.Append);
            }
        }

        private static Texture3D DummyVolume()
        {
            if (dummyVolume != null)
                return dummyVolume;
            dummyVolume = new Texture3D(1, 1, 1, TextureFormat.RGBA32, false)
            {
                name = "PlumeTileDummyVolume",
                hideFlags = HideFlags.HideAndDontSave,
            };
            dummyVolume.SetPixels32(new[] { new Color32(128, 128, 128, 0) });
            dummyVolume.Apply(false);
            return dummyVolume;
        }

        private static void EnsureCpuCapacity(int needed)
        {
            if (needed <= rawParticles.Length)
                return;
            var cap = Mathf.Min(MaxParticles, Mathf.NextPowerOfTwo(needed));
            Array.Resize(ref rawParticles, cap);
            Array.Resize(ref sortKeys, cap);
            Array.Resize(ref sortKeysTmp, cap);
            Array.Resize(ref sortIndices, cap);
            Array.Resize(ref sortIndicesTmp, cap);
        }

        // Convert non-negative float to order-preserving uint32 (IEEE 754 bit pattern).
        [StructLayout(LayoutKind.Explicit)]
        private struct FloatUint
        {
            [FieldOffset(0)] public float F;
            [FieldOffset(0)] public uint U;
        }

        private static uint FloatToKey(float v)
        {
            var fu = default(FloatUint);
            fu.F = v;
            return fu.U;
        }

        // Fast O(N) 3-pass byte radix sort (bits 8..31: ~0.003% depth precision, zero alloc).
        private static void RadixSortFrontToBack(int count)
        {
            var srcK = sortKeys;
            var dstK = sortKeysTmp;
            var srcI = sortIndices;
            var dstI = sortIndicesTmp;
            for (var shift = 8; shift < 32; shift += 8)
            {
                Array.Clear(RadixCounts, 0, 256);
                for (var i = 0; i < count; i++)
                    RadixCounts[(srcK[i] >> shift) & 0xFFu]++;
                var sum = 0;
                for (var b = 0; b < 256; b++)
                {
                    var c = RadixCounts[b];
                    RadixCounts[b] = sum;
                    sum += c;
                }
                for (var i = 0; i < count; i++)
                {
                    var key = srcK[i];
                    var pos = RadixCounts[(key >> shift) & 0xFFu]++;
                    dstK[pos] = key;
                    dstI[pos] = srcI[i];
                }
                var tk = srcK; srcK = dstK; dstK = tk;
                var ti = srcI; srcI = dstI; dstI = ti;
            }
            if (srcI != sortIndices)
                Array.Copy(srcI, 0, sortIndices, 0, count);
        }

        private static void Fill(CameraBuffers buffers, Camera camera)
        {
            var buf = buffers.Before;
            buf.Clear();
            buffers.After.Clear();

            var cs = StackHost.Assets.PlumeTileShader;
            if (cs == null)
                return;
            EnsureKernels(cs);
            EnsureHullBuffer();

            var eye = camera.transform.position;
            var linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var look = PlumeCurrent.Look;
            var growMax = Mathf.Max(1f, look.Grow);

            // Gather all active SixWay particles (Cloud, Soot, Vents) from every visible plume
            Slices.Clear();
            var total = 0;
            Texture lightA = null, lightB = null, wispTex = null;
            Material sharedMat = null;
            ParticleSystemRenderer bestRenderer = null;
            var bestSliceCount = 0;

            var minWorld = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var maxWorld = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var maxRadius = 0f;

            var plumes = ChimneyPlume.Plumes;
            for (var pIdx = 0; pIdx < plumes.Count && total < MaxParticles; pIdx++)
            {
                var plume = plumes[pIdx];
                if (plume == null || !plume.CanTileRender)
                    continue;
                var cloudRenderer = plume.CloudRenderer;
                if (cloudRenderer == null || (camera.cullingMask & (1 << cloudRenderer.gameObject.layer)) == 0)
                    continue;
                var mat = plume.CloudMaterial;
                if (mat == null)
                    continue;
                if (sharedMat == null)
                {
                    sharedMat = mat;
                    lightA = mat.GetTexture(MatLightA);
                    lightB = mat.GetTexture(MatLightB);
                    wispTex = mat.GetTexture(MatWispTex);
                }
                var sliceStart = total;
                // Always read post-simulation positions from ParticleSystem in OnPreRender
                // (ChimneyPlume.Update runs before Unity advances particles by velocity*dt;
                // reading Update()-time positions lags moving locomotives aft of the stack).
                total = AppendSystem(plume.SmokeSystem, plume.SmokeShapeData, plume.SmokeExtraData,
                    eye, linear, total, ref minWorld, ref maxWorld, ref maxRadius);
                total = AppendSystem(plume.SootSystem, plume.SootShapeData, plume.SootExtraData,
                    eye, linear, total, ref minWorld, ref maxWorld, ref maxRadius);
                var vents = plume.Vents;
                if (vents != null && vents.Count > 0)
                    total = AppendVents(vents, eye, linear, total, ref minWorld, ref maxWorld, ref maxRadius);

                var sliceCount = total - sliceStart;
                if (sliceCount > 0)
                {
                    Slices.Add(new PlumeSlice { Plume = plume, Start = sliceStart, Count = sliceCount });
                    if (sliceCount > bestSliceCount)
                    {
                        bestSliceCount = sliceCount;
                        bestRenderer = cloudRenderer;
                        sharedMat = mat;
                    }
                }
            }

            if (total == 0 || sharedMat == null || lightA == null || lightB == null || wispTex == null)
            {
                buf.SetGlobalFloat(IdTileReady, 0f);
                return;
            }

            // Compute tight screen-space bounding rectangle of all active particles (aligned to 32x32, 16x16, or 8x8 tiles)
            var width = camera.pixelWidth;
            var height = camera.pixelHeight;
            var pixels = width * height;
            var useVrs4 = look.TileVrs >= 2.5f || (look.TileVrs > 0.5f && pixels > 3800000);
            var useVrs = useVrs4 || look.TileVrs >= 1.5f || (look.TileVrs > 0.5f && pixels >= 900000);
            var tilePx = useVrs4 ? 32 : (useVrs ? 16 : 8);
            var vp = camera.projectionMatrix * camera.worldToCameraMatrix;
            ComputeScreenTileRect(minWorld, maxWorld, maxRadius * growMax, eye, vp, width, height, tilePx,
                out var originX, out var originY, out var tilesX, out var tilesY);
            if (tilesX <= 0 || tilesY <= 0)
            {
                buf.SetGlobalFloat(IdTileReady, 0f);
                return;
            }

            // Sort all particles globally FRONT-TO-BACK by squared distance from eye
            RadixSortFrontToBack(total);
            for (var sorted = 0; sorted < total; sorted++)
                rawParticles[sortIndices[sorted]].DstSortedIndex = (uint)sorted;

            EnsureParticleBuffers(total);
            var rawBuffer = RawRing[rawRingIdx];
            rawRingIdx = (rawRingIdx + 1) % RawRingCount;
            rawBuffer.SetData(rawParticles, 0, 0, total);

            var coarseW = (width + 63) >> 6;
            var coarseH = (height + 63) >> 6;
            var wordCount = (total + 31) >> 5;
            var wordStride = wordCount;
            EnsureMaskBuffer(coarseW * coarseH * wordStride);

            // Set frame / camera / lighting / look uniforms
            var proj = camera.projectionMatrix;
            var invM00 = 1f / proj.m00;
            var invM11 = 1f / proj.m11;
            var camFwd = camera.transform.forward;
            var camRight = camera.transform.right;
            var camUp = camera.transform.up;
            var rayOrigin = camFwd + camRight * ((-1f + proj.m02) * invM00) + camUp * ((-1f + proj.m12) * invM11);
            var rayRight = camRight * (2f * invM00);
            var rayUp = camUp * (2f * invM11);
            var halfHOverTan = 0.5f * height * proj.m11;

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

            // Sun, sky, scattered, and fog globals (matching ChimneySmoke.shader & PlumeOffscreen.cs)
            var sun = ChimneyPlume.Sun();
            Vector3 toSun;
            Color sunCol;
            if (sun == null || !sun.isActiveAndEnabled)
            {
                toSun = Vector3.up;
                sunCol = Color.black;
            }
            else
            {
                toSun = -sun.transform.forward;
                if (!linear)
                    sunCol = sun.color * sun.intensity;
                else if (GraphicsSettings.lightsUseLinearIntensity)
                    sunCol = sun.color.linear * sun.intensity;
                else
                    sunCol = (sun.color * sun.intensity).linear;
            }

            SphericalHarmonicsL2 probe;
            if (bestRenderer != null && bestRenderer.lightProbeUsage != LightProbeUsage.Off)
                LightProbes.GetInterpolatedProbe(bestRenderer.bounds.center, bestRenderer, out probe);
            else
                probe = RenderSettings.ambientProbe;
            probe.Evaluate(AmbientDirs, AmbientSamples);
            // ChimneySmoke.shader is compiled in the FX bundle project
            // (m_ActiveColorSpace = Gamma), so UnityCG's ShadeSH9 applies
            // LinearToGammaSpace(res) to the linear SH result. Match that
            // exact transfer function so tiled smoke matches ChimneySmoke.
            var skyAbove = LinearToUnityGamma(AmbientSamples[0]);
            var skyBelow = LinearToUnityGamma(AmbientSamples[1]);
            var sunRgb = new Vector3(sunCol.r, sunCol.g, sunCol.b);
            var sunBright = sunRgb.x * 0.299f + sunRgb.y * 0.587f + sunRgb.z * 0.114f;
            var skyLuma = Mathf.Max(skyAbove.x * 0.299f + skyAbove.y * 0.587f + skyAbove.z * 0.114f, 1e-3f);
            var skyHue = skyAbove / skyLuma;
            var scattered = Vector3.Lerp(sunRgb, skyHue * sunBright, look.ShadeSky);

            var skyStrength = sharedMat.GetFloat(MatSkyStrength);
            var sunStrength = sharedMat.GetFloat(MatSunStrength);
            var maxLight = sharedMat.GetFloat(MatMaxLight);
            var grey = sharedMat.GetFloat(MatGrey);
            var invFade = sharedMat.GetFloat(MatInvFade);
            var sixShade = look.RollShade;

            var fogMode = 0f;
            var fogParams = Vector4.zero;
            var fogColor = RenderSettings.fogColor;
            if (linear) fogColor = fogColor.linear;
            if (RenderSettings.fog)
            {
                switch (RenderSettings.fogMode)
                {
                    case FogMode.Linear:
                        fogMode = 1f;
                        fogParams = new Vector4(0f, RenderSettings.fogStartDistance,
                            1f / Mathf.Max(RenderSettings.fogEndDistance - RenderSettings.fogStartDistance, 1e-4f), 0f);
                        break;
                    case FogMode.Exponential:
                        fogMode = 2f;
                        fogParams = new Vector4(RenderSettings.fogDensity, 0f, 0f, 0f);
                        break;
                    case FogMode.ExponentialSquared:
                        fogMode = 3f;
                        fogParams = new Vector4(RenderSettings.fogDensity, 0f, 0f, 0f);
                        break;
                }
            }

            var wispAgeFrom = sharedMat.GetFloat(MatWispAgeFrom);
            var wispAgeTo = sharedMat.GetFloat(MatWispAgeTo);
            var thinWispFrom = sharedMat.GetFloat(MatThinWispAgeFrom);
            var thinWispTo = sharedMat.GetFloat(MatThinWispAgeTo);
            var wispReach = sharedMat.GetFloat(MatWispReach);
            var nearRange = look.NearFadeTo - look.NearFadeFrom;
            var nearInv = nearRange > 1e-4f ? 1f / nearRange : 0f;

            // Bind frame globals to ComputeShader via CommandBuffer
            buf.SetComputeMatrixParam(cs, IdViewProj, vp);
            // Unflipped camera.projectionMatrix: v=0 is bottom, v=1 is top (gCameraPos.w = 0).
            buf.SetComputeVectorParam(cs, IdCameraPos, new Vector4(eye.x, eye.y, eye.z, 0f));
            buf.SetComputeVectorParam(cs, IdCameraUp, new Vector4(camUp.x, camUp.y, camUp.z, halfHOverTan));
            buf.SetComputeVectorParam(cs, IdCameraForward, new Vector4(camFwd.x, camFwd.y, camFwd.z, near));
            buf.SetComputeVectorParam(cs, IdScreenSize, new Vector4(width, height, 1f / width, 1f / height));
            buf.SetComputeVectorParam(cs, IdZBufferParams, zBufferParams);
            buf.SetComputeVectorParam(cs, IdRayOrigin, new Vector4(rayOrigin.x, rayOrigin.y, rayOrigin.z, 0f));
            buf.SetComputeVectorParam(cs, IdRayRight, new Vector4(rayRight.x, rayRight.y, rayRight.z, 0f));
            buf.SetComputeVectorParam(cs, IdRayUp, new Vector4(rayUp.x, rayUp.y, rayUp.z, 0f));

            buf.SetComputeVectorParam(cs, IdToSun, new Vector4(toSun.x, toSun.y, toSun.z, sixShade));
            var sunDirScale = (1f - sixShade) * sunStrength;
            buf.SetComputeVectorParam(cs, IdSunColor, new Vector4(sunRgb.x * sunDirScale, sunRgb.y * sunDirScale, sunRgb.z * sunDirScale, maxLight));
            var scatScale = sixShade * sunStrength;
            buf.SetComputeVectorParam(cs, IdScatteredColor, new Vector4(scattered.x * scatScale, scattered.y * scatScale, scattered.z * scatScale, grey));
            buf.SetComputeVectorParam(cs, IdSkyAbove, new Vector4(skyAbove.x * skyStrength, skyAbove.y * skyStrength, skyAbove.z * skyStrength, invFade));
            buf.SetComputeVectorParam(cs, IdSkyBelow, new Vector4(skyBelow.x * skyStrength, skyBelow.y * skyStrength, skyBelow.z * skyStrength, look.SootAlbedo));
            buf.SetComputeVectorParam(cs, IdFogColor, new Vector4(fogColor.r, fogColor.g, fogColor.b, fogMode));
            buf.SetComputeVectorParam(cs, IdFogParams, fogParams);

            buf.SetComputeVectorParam(cs, IdLookA, new Vector4(look.Fray, look.ThickFloor, look.LeastOpacity, look.Grow));
            buf.SetComputeVectorParam(cs, IdLookB, new Vector4(wispReach, look.WispFadeFrom, look.WispPuffLight / 0.364f, look.FringeShare));
            buf.SetComputeVectorParam(cs, IdLookC, new Vector4(look.NearFadeFrom, nearInv, look.WispBelow, Mathf.Max(look.WispBelow + 0.01f, look.WispAbove)));
            buf.SetComputeVectorParam(cs, IdLookD, new Vector4(look.Fringe, look.FringeRimFrom, Mathf.Max(look.FringeRimFrom + 0.01f, look.FringeRimTo), look.FringeCore));
            buf.SetComputeVectorParam(cs, IdLookE, new Vector4(look.SmokeFringe, look.SmokeFringeRimFrom, Mathf.Max(look.SmokeFringeRimFrom + 0.01f, look.SmokeFringeRimTo), look.SmokeFringeCore));
            buf.SetComputeVectorParam(cs, IdLookF, new Vector4(sharedMat.GetFloat(MatSixColumns), sharedMat.GetFloat(MatSixRows), sharedMat.GetFloat(MatSixFrames), sharedMat.GetFloat(MatWisps)));
            buf.SetComputeVectorParam(cs, IdLookG, new Vector4(look.WispCoherence, look.WispHold, look.WispSheet, look.WispBlend));
            buf.SetComputeVectorParam(cs, IdLookH, new Vector4(wispAgeFrom, wispAgeTo, thinWispFrom, thinWispTo));
            buf.SetComputeVectorParam(cs, IdLookI, new Vector4(look.SixPlume, look.Terminator, QualitySettings.softParticles ? 1f : 0f, 0f));

            // Pass 1: PrepareParticles (per plume, using each plume's own 3D volume)
            buf.SetComputeBufferParam(cs, kPrepare, IdRawParticles, rawBuffer);
            buf.SetComputeBufferParam(cs, kPrepare, IdHullLut, hullBuffer);
            buf.SetComputeBufferParam(cs, kPrepare, IdBoundsRW, boundsBuffer);
            buf.SetComputeBufferParam(cs, kPrepare, IdCullRW, cullBuffer);
            buf.SetComputeBufferParam(cs, kPrepare, IdShadeRW, shadeBuffer);
            var dummy = DummyVolume();
            for (var s = 0; s < Slices.Count; s++)
            {
                var slice = Slices[s];
                var vol = slice.Plume.Volume;
                var shownTex = vol != null ? vol.ShownTexture : null;
                var prevTex = vol != null ? vol.PrevTexture : null;
                var volOn = shownTex != null && look.Volume > 0f;
                buf.SetComputeIntParam(cs, IdRawOffset, slice.Start);
                buf.SetComputeIntParam(cs, IdRawCount, slice.Count);
                buf.SetComputeFloatParam(cs, IdPuffAgeScale, slice.Plume.LastPuffAgeScale);
                // Each dispatch owns one plume. Always set strength so an unlit
                // engine never inherits the previous engine's fire or lamps.
                var localStrength = slice.Plume.LocalLightStrength;
                buf.SetComputeFloatParam(cs, IdLocalStrength, localStrength);
                if (localStrength > 0f)
                {
                    buf.SetComputeVectorArrayParam(cs, IdLocalPlaces, slice.Plume.LocalLightPlaces);
                    buf.SetComputeVectorArrayParam(cs, IdLocalColors, slice.Plume.LocalLightColors);
                }
                buf.SetComputeFloatParam(cs, IdVolumeStrength, volOn ? look.Volume : 0f);
                buf.SetComputeFloatParam(cs, IdVolumeBlend, volOn ? vol.CurrentBlend : 1f);
                buf.SetComputeMatrixParam(cs, IdVolumeMap, volOn ? vol.ShownWorldToVolume : Matrix4x4.identity);
                buf.SetComputeMatrixParam(cs, IdVolumePrevMap, volOn ? vol.PrevWorldToVolume : Matrix4x4.identity);
                buf.SetComputeMatrixParam(cs, IdVolumeToWorld, volOn ? vol.SpaceToWorld : Matrix4x4.identity);
                buf.SetComputeTextureParam(cs, kPrepare, IdVolumeTex, volOn ? shownTex : dummy);
                buf.SetComputeTextureParam(cs, kPrepare, IdVolumePrev, volOn && prevTex != null ? prevTex : dummy);
                buf.DispatchCompute(cs, kPrepare, (slice.Count + 63) >> 6, 1, 1);
            }

            // Pass 2: Tile-centric 64x64 coarse binning over active bbox (zero atomics, no ClearTiles needed!)
            buf.SetComputeIntParam(cs, IdTotalParticles, total);
            buf.SetComputeIntParam(cs, IdCoarseWidth, coarseW);
            buf.SetComputeIntParam(cs, IdCoarseHeight, coarseH);
            buf.SetComputeIntParam(cs, IdWordCount, wordCount);
            buf.SetComputeIntParam(cs, IdWordStride, wordStride);
            buf.SetComputeIntParam(cs, IdTileOriginX, originX);
            buf.SetComputeIntParam(cs, IdTileOriginY, originY);
            var coarseStartX = originX >> 6;
            var coarseStartY = originY >> 6;
            var coarseEndX = Mathf.Min(coarseW - 1, (originX + tilesX * tilePx - 1) >> 6);
            var coarseEndY = Mathf.Min(coarseH - 1, (originY + tilesY * tilePx - 1) >> 6);
            buf.SetComputeBufferParam(cs, kBin, IdBounds, boundsBuffer);
            buf.SetComputeBufferParam(cs, kBin, IdCoarseMaskRW, coarseMaskBuffer);
            buf.DispatchCompute(cs, kBin, coarseEndX - coarseStartX + 1, coarseEndY - coarseStartY + 1, 1);

            // Pass 3: Allocate output RT(s) & dispatch shading over tight screen bbox
            var desc = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGBHalf, 0)
            {
                enableRandomWrite = true,
                sRGB = false,
                msaaSamples = 1,
                useMipMap = false,
            };
            buf.GetTemporaryRT(IdTileTex, desc, FilterMode.Point);

            if (useVrs)
            {
                var halfW = (width + 1) >> 1;
                var halfH = (height + 1) >> 1;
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
                buf.GetTemporaryRT(IdHalfTex, halfDesc, FilterMode.Bilinear);
                buf.GetTemporaryRT(IdEdgeFlagTex, flagDesc, FilterMode.Bilinear);

                var qMinX = originX >> 1;
                var qMinY = originY >> 1;
                var qPerTile = useVrs4 ? 16 : 8;
                var qMaxX = Mathf.Min(halfW - 1, qMinX + tilesX * qPerTile - 1);
                var qMaxY = Mathf.Min(halfH - 1, qMinY + tilesY * qPerTile - 1);
                buf.SetGlobalVector(IdHalfClamp, new Vector4(
                    (qMinX + 0.5f) / halfW, (qMinY + 0.5f) / halfH,
                    (qMaxX + 0.5f) / halfW, (qMaxY + 0.5f) / halfH));
                buf.SetGlobalVector(IdHalfInvSize, new Vector4(0.5f / halfW, 0.5f / halfH, 0f, 0f));
            }

            if (useVrs4)
            {
                var maxEdgeTiles = ((width + 7) >> 3) * ((height + 7) >> 3);
                var maxDetailTiles = ((width + 15) >> 4) * ((height + 15) >> 4);
                EnsureIndirectBuffers(maxEdgeTiles, maxDetailTiles);
#if !PUBLIC_RELEASE
                lastCoarseTiles = tilesX * tilesY;
#endif

                // Reset append counters before dispatch
                edgeTileListBuffer.SetCounterValue(0u);
                detailTileListBuffer.SetCounterValue(0u);

                // Pass 3A: 4x4 coarse interior shading + exact depth-edge & detail tile classification
                buf.SetComputeBufferParam(cs, kShadeVrs4Coarse, IdBounds, boundsBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Coarse, IdCull, cullBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Coarse, IdShade, shadeBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Coarse, IdCoarseMask, coarseMaskBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Coarse, IdEdgeTileListRW, edgeTileListBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Coarse, IdDetailTileListRW, detailTileListBuffer);
                buf.SetComputeTextureParam(cs, kShadeVrs4Coarse, IdLightA, lightA);
                buf.SetComputeTextureParam(cs, kShadeVrs4Coarse, IdLightB, lightB);
                buf.SetComputeTextureParam(cs, kShadeVrs4Coarse, IdWispTex, wispTex);
                buf.SetComputeTextureParam(cs, kShadeVrs4Coarse, IdOutputHalf, IdHalfTex);
                buf.SetComputeTextureParam(cs, kShadeVrs4Coarse, IdEdgeFlag, IdEdgeFlagTex);
                buf.DispatchCompute(cs, kShadeVrs4Coarse, tilesX, tilesY, 1);

                buf.CopyCounterValue(edgeTileListBuffer, indirectArgsBuffer, 0u);
                buf.CopyCounterValue(detailTileListBuffer, indirectArgsBuffer, 12u);

                // Pass 3B: Indirect lockstep 8x8 exact 1x1 depth-edge shading
                buf.SetComputeBufferParam(cs, kShadeVrs4Edge, IdBounds, boundsBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Edge, IdCull, cullBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Edge, IdShade, shadeBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Edge, IdCoarseMask, coarseMaskBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Edge, IdEdgeTileList, edgeTileListBuffer);
                buf.SetComputeTextureParam(cs, kShadeVrs4Edge, IdLightA, lightA);
                buf.SetComputeTextureParam(cs, kShadeVrs4Edge, IdLightB, lightB);
                buf.SetComputeTextureParam(cs, kShadeVrs4Edge, IdWispTex, wispTex);
                buf.SetComputeTextureParam(cs, kShadeVrs4Edge, IdOutput, IdTileTex);
                buf.SetComputeTextureParam(cs, kShadeVrs4Edge, IdOutputHalf, IdHalfTex);
                buf.DispatchCompute(cs, kShadeVrs4Edge, indirectArgsBuffer, 0u);

                // Pass 3C: Indirect lockstep 16x16 2x2 high-contrast smoke detail refinement
                buf.SetComputeBufferParam(cs, kShadeVrs4Detail, IdBounds, boundsBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Detail, IdCull, cullBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Detail, IdShade, shadeBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Detail, IdCoarseMask, coarseMaskBuffer);
                buf.SetComputeBufferParam(cs, kShadeVrs4Detail, IdDetailTileList, detailTileListBuffer);
                buf.SetComputeTextureParam(cs, kShadeVrs4Detail, IdLightA, lightA);
                buf.SetComputeTextureParam(cs, kShadeVrs4Detail, IdLightB, lightB);
                buf.SetComputeTextureParam(cs, kShadeVrs4Detail, IdWispTex, wispTex);
                buf.SetComputeTextureParam(cs, kShadeVrs4Detail, IdOutputHalf, IdHalfTex);
                buf.DispatchCompute(cs, kShadeVrs4Detail, indirectArgsBuffer, 12u);
            }
            else
            {
                var shadeKernel = useVrs ? kShadeVrs : kShade;
                buf.SetComputeBufferParam(cs, shadeKernel, IdBounds, boundsBuffer);
                buf.SetComputeBufferParam(cs, shadeKernel, IdCull, cullBuffer);
                buf.SetComputeBufferParam(cs, shadeKernel, IdShade, shadeBuffer);
                buf.SetComputeBufferParam(cs, shadeKernel, IdCoarseMask, coarseMaskBuffer);
                buf.SetComputeTextureParam(cs, shadeKernel, IdLightA, lightA);
                buf.SetComputeTextureParam(cs, shadeKernel, IdLightB, lightB);
                buf.SetComputeTextureParam(cs, shadeKernel, IdWispTex, wispTex);
                buf.SetComputeTextureParam(cs, shadeKernel, IdOutput, IdTileTex);
                if (useVrs)
                {
                    buf.SetComputeTextureParam(cs, shadeKernel, IdOutputHalf, IdHalfTex);
                    buf.SetComputeTextureParam(cs, shadeKernel, IdEdgeFlag, IdEdgeFlagTex);
                }
                buf.DispatchCompute(cs, shadeKernel, tilesX, tilesY, 1);
            }

            // Composite overlay parameters (tight UV rect)
            var minU = (float)originX / width;
            var minV = (float)originY / height;
            var maxU = Mathf.Min(1f, (float)(originX + tilesX * tilePx) / width);
            var maxV = Mathf.Min(1f, (float)(originY + tilesY * tilePx) / height);
            buf.SetGlobalVector(IdTileRect, new Vector4(minU, minV, maxU, maxV));
            buf.SetGlobalFloat(IdTileFlipY, SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            buf.SetGlobalFloat(IdTileVrs, useVrs ? 1f : 0f);
            buf.SetGlobalFloat(IdTileReady, 1f);

            buffers.After.SetGlobalFloat(IdTileReady, 0f);
            buffers.After.ReleaseTemporaryRT(IdTileTex);
            if (useVrs)
            {
                buffers.After.ReleaseTemporaryRT(IdHalfTex);
                buffers.After.ReleaseTemporaryRT(IdEdgeFlagTex);
            }
        }

        private static int AppendSystem(ParticleSystem system, List<Vector4> shapes, List<Vector4> extras,
            Vector3 eye, bool linear, int total, ref Vector3 minWorld, ref Vector3 maxWorld, ref float maxRadius)
        {
            if (system == null || system.particleCount == 0 || shapes == null || extras == null)
                return total;
            var cap = system.main.maxParticles;
            if (tempParticles.Length < cap)
                tempParticles = new ParticleSystem.Particle[cap];
            var n = system.GetParticles(tempParticles);
            var usable = Mathf.Min(n, Mathf.Min(shapes.Count, extras.Count));
            if (usable <= 0)
                return total;
            var add = Mathf.Min(usable, MaxParticles - total);
            if (add <= 0)
                return total;
            EnsureCpuCapacity(total + add);

            var main = system.main;
            var simSpace = main.simulationSpace;
            Transform spaceTransform = null;
            if (simSpace == ParticleSystemSimulationSpace.Local)
                spaceTransform = system.transform;
            else if (simSpace == ParticleSystemSimulationSpace.Custom)
                spaceTransform = main.customSimulationSpace;

            var hasSpace = spaceTransform != null;
            var toWorld = hasSpace ? spaceTransform.localToWorldMatrix : Matrix4x4.identity;

            var rgbLut = linear ? ByteToLinear : ByteToFloat;
            var aLut = ByteToFloat;
            for (var i = 0; i < add; i++)
            {
                ref var p = ref tempParticles[i];
                var c32 = p.startColor;
                if (c32.a == 0)
                    continue;
                var sz = p.startSize;
                if (sz <= 1e-4f)
                    continue;
                var pos = hasSpace ? toWorld.MultiplyPoint3x4(p.position) : p.position;
                var rad = 0.5f * sz;
                if (rad > maxRadius) maxRadius = rad;
                if (pos.x < minWorld.x) minWorld.x = pos.x;
                if (pos.y < minWorld.y) minWorld.y = pos.y;
                if (pos.z < minWorld.z) minWorld.z = pos.z;
                if (pos.x > maxWorld.x) maxWorld.x = pos.x;
                if (pos.y > maxWorld.y) maxWorld.y = pos.y;
                if (pos.z > maxWorld.z) maxWorld.z = pos.z;

                var dx = pos.x - eye.x;
                var dy = pos.y - eye.y;
                var dz = pos.z - eye.z;
                sortKeys[total] = FloatToKey(dx * dx + dy * dy + dz * dz);
                sortIndices[total] = total;
                rawParticles[total] = new RawParticle
                {
                    PosSize = new Vector4(pos.x, pos.y, pos.z, sz),
                    Color = new Vector4(rgbLut[c32.r], rgbLut[c32.g], rgbLut[c32.b], aLut[c32.a]),
                    Custom1 = shapes[i],
                    Custom2 = extras[i],
                };
                total++;
            }
            return total;
        }

        private static int AppendVents(SteamVents vents, Vector3 eye, bool linear, int total,
            ref Vector3 minWorld, ref Vector3 maxWorld, ref float maxRadius)
        {
            var buf = vents.Buffer;
            var shapes = vents.TileShapeData;
            var extras = vents.TileExtraData;
            var usable = Mathf.Min(vents.Count, Mathf.Min(shapes.Count, extras.Count));
            if (usable <= 0)
                return total;
            var add = Mathf.Min(usable, MaxParticles - total);
            if (add <= 0)
                return total;
            EnsureCpuCapacity(total + add);

            var spaceTransform = vents.SimSpace;
            var hasSpace = spaceTransform != null;
            var toWorld = hasSpace ? spaceTransform.localToWorldMatrix : Matrix4x4.identity;

            var rgbLut = linear ? ByteToLinear : ByteToFloat;
            var aLut = ByteToFloat;
            for (var i = 0; i < add; i++)
            {
                ref var p = ref buf[i];
                var c32 = p.startColor;
                if (c32.a == 0)
                    continue;
                var sz = p.startSize;
                if (sz <= 1e-4f)
                    continue;
                var pos = hasSpace ? toWorld.MultiplyPoint3x4(p.position) : p.position;
                var rad = 0.5f * sz;
                if (rad > maxRadius) maxRadius = rad;
                if (pos.x < minWorld.x) minWorld.x = pos.x;
                if (pos.y < minWorld.y) minWorld.y = pos.y;
                if (pos.z < minWorld.z) minWorld.z = pos.z;
                if (pos.x > maxWorld.x) maxWorld.x = pos.x;
                if (pos.y > maxWorld.y) maxWorld.y = pos.y;
                if (pos.z > maxWorld.z) maxWorld.z = pos.z;

                var dx = pos.x - eye.x;
                var dy = pos.y - eye.y;
                var dz = pos.z - eye.z;
                sortKeys[total] = FloatToKey(dx * dx + dy * dy + dz * dz);
                sortIndices[total] = total;
                rawParticles[total] = new RawParticle
                {
                    PosSize = new Vector4(pos.x, pos.y, pos.z, sz),
                    Color = new Vector4(rgbLut[c32.r], rgbLut[c32.g], rgbLut[c32.b], aLut[c32.a]),
                    Custom1 = shapes[i],
                    Custom2 = extras[i],
                };
                total++;
            }
            return total;
        }

        private static void ComputeScreenTileRect(Vector3 minW, Vector3 maxW, float pad, Vector3 eye, Matrix4x4 vp,
            int width, int height, int tilePx, out int originX, out int originY, out int tilesX, out int tilesY)
        {
            var tileMask = ~(tilePx - 1);
            var tileShift = tilePx == 32 ? 5 : (tilePx == 16 ? 4 : 3);
            minW -= Vector3.one * pad;
            maxW += Vector3.one * pad;
            // Camera inside expanded AABB: cover full viewport
            if (eye.x >= minW.x && eye.x <= maxW.x && eye.y >= minW.y && eye.y <= maxW.y && eye.z >= minW.z && eye.z <= maxW.z)
            {
                originX = 0;
                originY = 0;
                tilesX = (width + tilePx - 1) >> tileShift;
                tilesY = (height + tilePx - 1) >> tileShift;
                return;
            }
            float minX = width, minY = height, maxX = -1f, maxY = -1f;
            var anyBehind = false;
            var anyFront = false;
            for (var c = 0; c < 8; c++)
            {
                var pt = new Vector4(
                    (c & 1) == 0 ? minW.x : maxW.x,
                    (c & 2) == 0 ? minW.y : maxW.y,
                    (c & 4) == 0 ? minW.z : maxW.z, 1f);
                var clip = vp * pt;
                if (clip.w <= 1e-4f)
                {
                    anyBehind = true;
                    continue;
                }
                anyFront = true;
                var invW = 1f / clip.w;
                var px = (clip.x * invW * 0.5f + 0.5f) * width;
                var py = (clip.y * invW * 0.5f + 0.5f) * height;
                if (px < minX) minX = px;
                if (py < minY) minY = py;
                if (px > maxX) maxX = px;
                if (py > maxY) maxY = py;
            }
            if (!anyFront)
            {
                originX = originY = tilesX = tilesY = 0;
                return;
            }
            if (anyBehind)
            {
                originX = 0;
                originY = 0;
                tilesX = (width + tilePx - 1) >> tileShift;
                tilesY = (height + tilePx - 1) >> tileShift;
                return;
            }
            if (maxX < 0f || maxY < 0f || minX >= width || minY >= height)
            {
                originX = originY = tilesX = tilesY = 0;
                return;
            }
            var x0 = Mathf.Clamp(Mathf.FloorToInt(minX), 0, width - 1) & tileMask;
            var y0 = Mathf.Clamp(Mathf.FloorToInt(minY), 0, height - 1) & tileMask;
            var x1 = Mathf.Min(width, (Mathf.Clamp(Mathf.CeilToInt(maxX), 0, width) + tilePx - 1) & tileMask);
            var y1 = Mathf.Min(height, (Mathf.Clamp(Mathf.CeilToInt(maxY), 0, height) + tilePx - 1) & tileMask);
            originX = x0;
            originY = y0;
            tilesX = (x1 - x0 + tilePx - 1) >> tileShift;
            tilesY = (y1 - y0 + tilePx - 1) >> tileShift;
        }

        // Exact match to UnityCG.cginc LinearToGammaSpace(half3):
        // max(1.055 * pow(max(lin, 0), 0.416666667) - 0.055, 0)
        private static Vector3 LinearToUnityGamma(Color c)
        {
            var r = Mathf.Max(0f, c.r);
            var g = Mathf.Max(0f, c.g);
            var b = Mathf.Max(0f, c.b);
            return new Vector3(
                Mathf.Max(1.055f * Mathf.Pow(r, 0.416666667f) - 0.055f, 0f),
                Mathf.Max(1.055f * Mathf.Pow(g, 0.416666667f) - 0.055f, 0f),
                Mathf.Max(1.055f * Mathf.Pow(b, 0.416666667f) - 0.055f, 0f));
        }

        private static void Detach(Camera camera, CameraBuffers buffers)
        {
            if (camera != null)
            {
                camera.RemoveCommandBuffer(Before, buffers.Before);
                camera.RemoveCommandBuffer(After, buffers.After);
            }
            Release(buffers);
        }

        private static void Release(CameraBuffers buffers)
        {
            buffers.Before.Release();
            buffers.After.Release();
        }

        private static void ReleaseGpuResources()
        {
            DetachAll();
            for (var r = 0; r < RawRingCount; r++)
            {
                RawRing[r]?.Release();
                RawRing[r] = null;
            }
            boundsBuffer?.Release(); boundsBuffer = null;
            cullBuffer?.Release(); cullBuffer = null;
            shadeBuffer?.Release(); shadeBuffer = null;
            coarseMaskBuffer?.Release(); coarseMaskBuffer = null;
            hullBuffer?.Release(); hullBuffer = null;
            indirectArgsBuffer?.Release(); indirectArgsBuffer = null;
            edgeTileListBuffer?.Release(); edgeTileListBuffer = null;
            detailTileListBuffer?.Release(); detailTileListBuffer = null;
            gpuParticleCapacity = 0;
            gpuMaskCapacity = 0;
            gpuEdgeTileCapacity = 0;
            gpuDetailTileCapacity = 0;
            if (dummyVolume != null)
            {
                Object.Destroy(dummyVolume);
                dummyVolume = null;
            }
        }

        private static void DetachAll()
        {
            foreach (var pair in Attached)
                Detach(pair.Key, pair.Value);
            Attached.Clear();
            Shader.SetGlobalFloat(IdTileReady, 0f);
            if (overlay != null)
                overlay.SetActive(false);
        }

        private static Mesh UnitQuad()
        {
            if (unitQuad != null)
                return unitQuad;
            unitQuad = new Mesh { name = "Realistic Firing: tiled smoke quad" };
            unitQuad.vertices = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(1f, 0f, 0f),
                new Vector3(1f, 1f, 0f),
                new Vector3(0f, 1f, 0f),
            };
            unitQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            unitQuad.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
            unitQuad.hideFlags = HideFlags.DontSave;
            return unitQuad;
        }
    }
}
