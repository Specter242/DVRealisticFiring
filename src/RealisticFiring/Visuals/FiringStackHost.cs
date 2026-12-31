using RealisticFiring.Core;
#if !PUBLIC_RELEASE
using RealisticFiring.Diagnostics;
#endif
using RealisticStackEffects;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>Realistic Firing as the chimney's effects' host (<see cref="StackHost"/>).</summary>
    internal static class FiringStackHost
    {
        public static void Install()
        {
            StackHost.Mod = Main.Mod;
            StackHost.Settings = new StackSettings();
            StackHost.Assets = new StackAssets();
            StackHost.StackGeometry = StackEffectsLink.TryGetStackGeometry;
#if !PUBLIC_RELEASE
            StackHost.PlumeTimed = start => PerfMeter.Stop(PerfSection.ChimneyPlume, start);
            StackHost.CameraTimed = start => PerfMeter.Stop(PerfSection.PlumeCamera, start);
            StackHost.PhaseTimed = PerfMeter.StopPlumePhase;
#endif
            StackHost.GuiScale = () => OverlayStyle.Scale;
        }

        private sealed class StackSettings : IStackSettings
        {
            public SmokeQuality SmokeQuality
            {
                get => Main.Settings.SmokeQuality;
                set => Main.Settings.SmokeQuality = value;
            }

            public SmokeSeason SmokeSeason => Main.Settings.SmokeSeason;
            public float SteamVisibility => PlumeSettings.ClampSteamVisibility(Main.Settings.SteamVisibility);
            public float WindStrength => PlumeSettings.ClampWindStrength(Main.Settings.WindStrength);
            public bool HeatShimmer => Main.Settings.HeatShimmer;
            public bool LocalSmokeLighting => Main.Settings.LocalSmokeLighting;
            public bool EngineSteam => Main.Settings.EngineSteam;
            public bool CustomEffects => Main.Session.CustomSmokeEffects;
#if !PUBLIC_RELEASE
            public int StatusLogInterval => Main.Settings.FireStatusLogInterval;
#endif
            public bool HalfResolutionAllowed => true;

#if !PUBLIC_RELEASE
            public bool DeveloperTools => Main.Settings.PlumeTestBedEnabled;

            public string TestBed
            {
                get => Main.Settings.PlumeTestBed;
                set => Main.Settings.PlumeTestBed = value;
            }
#endif

            public void Save() => Main.Settings.Save(Main.Mod);
        }

        private sealed class StackAssets : IStackAssets
        {
            public GameObject PlumePrefab => PlumeAssets.Prefab;
            public Material CompositeMaterial => PlumeAssets.PlumeCompositeMaterial;
            public Material DepthMaterial => PlumeAssets.PlumeDepthMaterial;
            public ComputeShader PlumeTileShader => PlumeAssets.PlumeTileShader;
            public Material PlumeTileCompositeMaterial => PlumeAssets.PlumeTileCompositeMaterial;
            public TextAsset PlumeHullAsset => PlumeAssets.PlumeHullAsset;
        }
    }
}
