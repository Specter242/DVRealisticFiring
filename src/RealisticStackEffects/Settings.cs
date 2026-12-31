using RealisticStackEffects.Core;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticStackEffects
{
    /// <summary>
    /// The player's settings, drawn by Unity Mod Manager's window (and read by
    /// other mods that list a mod's settings, the Comms Tablet's Settings
    /// app): the most used first, short labels ("(restart)" where it takes
    /// one) with the rest in their tooltips. The developer settings have no
    /// Draw: they are set in Settings.xml. Settings.xml keys on the field
    /// names, not their order.
    /// </summary>
    public class Settings : UnityModManager.ModSettings, IDrawable
    {
        [Header("Chimney smoke")]
        [Draw("Smoke quality", DrawType.ToggleGroup, Tooltip = SmokeDetail.Tooltip)]
        public SmokeQuality SmokeQuality = SmokeQuality.High;

        // The game has no temperature or humidity; the exhaust's white
        // steam needs both.
        [Draw("Season for the chimney's steam", DrawType.ToggleGroup, Tooltip =
            "How much white steam condenses: a summer afternoon's dry air shows little, a\n" +
            "damp dawn or the rain plenty, and winter the most. When DV Seasons is running,\n" +
            "its weather is used instead.")]
        public SmokeSeason SmokeSeason = SmokeSeason.Summer;

        [Draw("Steam visibility, ×", DrawType.Slider, Min = PlumeSettings.MinSteamVisibility, Max = PlumeSettings.MaxSteamVisibility, Precision = 1, Tooltip =
            "Scales how strongly exhaust steam shows in the air. 1 is realistic for the\n" +
            "weather; raise it for a fuller plume in dry summer air, or lower it for a\n" +
            "subtler one.")]
        public float SteamVisibility = PlumeSettings.DefaultSteamVisibility;

        [Draw("Plume wind, ×", DrawType.Slider, Min = PlumeSettings.MinWindStrength, Max = PlumeSettings.MaxWindStrength, Precision = 1, Tooltip =
            "Scales how strongly the weather's wind drifts the plume. 1 is normal; 0 is\n" +
            "still air.")]
        public float WindStrength = PlumeSettings.DefaultWindStrength;

        [Draw("Heat shimmer", Tooltip = "Shimmer above the stack. Needs custom smoke effects.")]
        public bool HeatShimmer = true;

        [Draw("Firebox and yard lighting on smoke", Tooltip =
            "At dusk and night, light the underside of the plume from the open fire door\n" +
            "and nearby yard lamps. Requires custom smoke effects.")]
        public bool LocalSmokeLighting = true;

        [Draw("Steam around the engine (restart)", Tooltip =
            "Draw the dynamo, cylinder cocks, safety valves, whistle, and leaks as the\n" +
            "chimney's steam, by the weather. Needs custom smoke effects; off, the game's own\n" +
            "puffs stay.")]
        public bool EngineSteam = true;

        [Draw("Custom smoke effects (restart)", Tooltip =
            "Use the mod's own chimney effects when their assets are installed. Off, the\n" +
            "plume drives the game's own smoke particles.")]
        public bool CustomSmokeEffects = true;

#if !PUBLIC_RELEASE
        // Developer builds only: the plume on the player's engine every this
        // many seconds (0 none), for the in-game checks.
        public int StatusLogInterval;
#endif

#if !PUBLIC_RELEASE
        public KeyBinding DevPlumeTestBedKey = new KeyBinding();

        public string PlumeTestBed = "";

        /// <summary>Whether the plume test bed's key is bound (a development setup).</summary>
        public bool PlumeTestBedEnabled => DevPlumeTestBedKey != null && DevPlumeTestBedKey.keyCode != KeyCode.None;
#endif

        public override void Save(UnityModManager.ModEntry modEntry) => Save(this, modEntry);

        public void OnChange()
        {
        }
    }
}
