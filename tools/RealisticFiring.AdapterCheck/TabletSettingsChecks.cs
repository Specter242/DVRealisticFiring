using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using HarmonyLib;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The settings as a settings list reads them from their Draw attributes
    /// (the Comms Tablet's Settings app; Unity Mod Manager's window is
    /// <see cref="SettingsMenu"/>): the window's tabs as headings, with its
    /// rows in its order, and the window's text from the same attributes; no one-time actions, developer
    /// settings, or saved state; the chimney's eight left out while Realistic
    /// Stack Effects draws the chimneys; the upgrade rules refitting the
    /// engines through OnChange; and a Settings.xml saved in the old order
    /// loading whole. With the Comms Tablet's assembly named, its own reader
    /// reads them.
    /// </summary>
    internal static class TabletSettingsChecks
    {
        private static readonly string[] Chimney = { "SmokeQuality", "SmokeSeason", "SteamVisibility", "WindStrength", "HeatShimmer", "LocalSmokeLighting", "RealisticSmoke", "CustomSmokeEffects", "EngineSteam" };

        private static readonly string[] UpgradeRules = { "BrickArch", "OverFireJets", "AutomaticFireDoor", "SniftingValves", "DriftingValve", "ByPassValves", "S282Stoker", "S282FeedPump", "S282Booster", "S282TwoPersonCab", "S282SecondAirPump", "S282OilBurner", "S060OilBurner", "Speedometer" };

        private static readonly string[] HostControlled = new[]
        {
            "ReplaceStockFireboxes", "LighterLightsCoal", "ShovelfulMass", "StartupShovelBoost", "RainWetsCoal", "ClinkerTendency", "CabooseStove",
            "RealisticInjectors", "InjectorTechniqueAndHeat", "SeparateInjectorSteamValve",
            "BoilerWaterImpurities", "BoilerWaterQuality", "BoilerWaterPace", "FusiblePlugs", "HotWaterAtEveryStand", "BoilerThermalShock", "SuperheaterCare",
            "RealisticCylinders", "CylinderWear", "UnlistedLocomotives", "RealisticOilBurners", "FitBoosters", "FitFeedPumps", "StokerJams",
            "UpgradeScope",
        }.Concat(UpgradeRules).ToArray();

        private static readonly string[] OneTime = { "GiveFireIron", "GiveFiringTablet", "GiveFiringManual", "GiveFiringChecklists", "GiveWoodCrate", "GiveRagTin", "ShowAddedControls", "RenewBoilerNow" };

        // The window's tabs and their rows, in order: the tablet's sections and theirs.
        private static readonly (string Heading, string[] Fields)[] Layout =
        {
            ("General", new[] { "Difficulty", "Units", "ShowOverlay", "ShowFiremanStatus", "ShowValveText", "HostHidesHud" }),
            ("Display", new[] { "ShowZonedCoalBed", "FireboxQuality", "AshpanGlow", "NearbyCabs" }.Concat(Chimney).ToArray()),
            ("Firing", new[] { "AimShovelThroughDoor", "Aim", "ShowAimLabel", "ShowAimKeypad", "ShovelfulMass", "StartupShovelBoost", "GrateLeverSensitivity",
                "ReplaceStockFireboxes", "LighterLightsCoal", "RainWetsCoal", "ClinkerTendency", "CabooseStove" }),
            ("Boiler", new[] { "RealisticInjectors", "InjectorTechniqueAndHeat", "SeparateInjectorSteamValve",
                "BoilerWaterImpurities", "BoilerWaterQuality", "BoilerWaterPace", "FusiblePlugs", "HotWaterAtEveryStand", "BoilerThermalShock", "SuperheaterCare" }),
            ("Engine", new[] { "ShowStokerJetValves", "StokerJams", "RealisticCylinders", "CylinderWear", "UnlistedLocomotives", "RealisticOilBurners", "FitBoosters", "FitFeedPumps" }),
            ("Upgrades", new[] { "UpgradeScope" }.Concat(UpgradeRules).ToArray()),
            ("Sound", new[] { "RealisticChuffs", "ChuffVolume", "OilBurnerVolume", "FeedPumpVolume", "LowWaterAlarmVolume", "SteamVentVolume", "StokerJetVolume", "BlowdownVolume" }),
            ("Keys", new[] { "OpenSettingsKey", "HandPumpKey", "ShakeGrateKey", "ToggleOverlayKey", "FiremanKey", "ShowControlsKey",
                "FiremanOffKey", "FiremanKeepAliveKey", "FiremanShuntingKey", "FiremanRoadKey", "FiremanNextKey",
                "FiremanHeavyAheadKey", "FiremanEasingOffKey" }),
        };

        private const string HandedOffRule = "#ChimneyHandedOff|True";
        private const string HostOverrideRule = "#HostOverridesActive|True";

        // A player's Settings.xml as 1.23.0 wrote it (its field order), set away from the defaults.
        private const string OldOrder = "<?xml version=\"1.0\" encoding=\"utf-8\"?><Settings>"
            + "<ReplaceStockFireboxes>false</ReplaceStockFireboxes><RealisticInjectors>false</RealisticInjectors>"
            + "<BoilerWaterQuality>Bad</BoilerWaterQuality><ClinkerTendency>2.5</ClinkerTendency><SteamVentVolume>0.5</SteamVentVolume>"
            + "<SmokeQuality>Low</SmokeQuality><FireboxQuality>Medium</FireboxQuality><SmokeSeason>Winter</SmokeSeason>"
            + "<ShovelfulMass>4.5</ShovelfulMass><Aim>Grate</Aim>"
            + "<OpenSettingsKey><keyCode>F9</keyCode><modifiers>0</modifiers></OpenSettingsKey>"
            + "<GrateLeverSensitivity>0.5</GrateLeverSensitivity>"
            + "<GiveFireIron>true</GiveFireIron><GiveFiringTablet>true</GiveFiringTablet><GiveFiringManual>true</GiveFiringManual><GiveFiringChecklists>true</GiveFiringChecklists><ShowAddedControls>true</ShowAddedControls>"
            + "<GiveWoodCrate>true</GiveWoodCrate><GiveRagTin>true</GiveRagTin>"
            + "<ShowOverlay>false</ShowOverlay><HostHidesHud>true</HostHidesHud><OverlayPage>2</OverlayPage>"
            + "<ShowZonedCoalBed>false</ShowZonedCoalBed><StokerJams>false</StokerJams>"
            + "<BrickArch>NeverFitted</BrickArch><OverFireJets>AlwaysFitted</OverFireJets><S282Booster>NeverFitted</S282Booster>"
            + "<RenewBoilerNow>true</RenewBoilerNow><LogCoalDeliveries>true</LogCoalDeliveries>"
            + "<KeysVersion>1</KeysVersion><DefaultsVersion>3</DefaultsVersion></Settings>";

        internal static void Run(Action<bool, string> check)
        {
            var drawn = Drawn().ToList();
            var expected = Layout.SelectMany(t => t.Fields).ToList();
            check(drawn.Select(d => d.Field.Name).SequenceEqual(expected),
                $"a settings list shows the window's rows in its order and nothing else ({drawn.Count} rows; no one-time action, developer setting, or saved state)"
                + (drawn.Select(d => d.Field.Name).SequenceEqual(expected) ? "" : ": " + string.Join(", ", drawn.Select(d => d.Field.Name))));
            // The valves' text under the crosshair: each player's own, on as it comes, and read each frame.
            var text = new Settings();
            var asked = 0;
            string Reading() { asked++; return "Atomizer: 40 %"; }
            var shownOn = text.ShowValveText && Visuals.HoverName.Shown(text, Reading, "Atomizer") == "Atomizer: 40 %"
                     && Visuals.HoverName.Shown(text, null, "Blower line valve") == "Blower line valve";
            text.ShowValveText = false;
            asked = 0;
            var shownOff = Visuals.HoverName.Shown(text, Reading, "Atomizer") == null
                      && Visuals.HoverName.Shown(text, null, "Blower line valve") == null && asked == 0;
            text.ShowValveText = true;
            check(shownOn && shownOff && Visuals.HoverName.Shown(text, null, "Blower line valve") == "Blower line valve",
                "Valve text by the crosshair is on as it comes; off, no valve or control shows its text, and on again it does at once");
            var headings = drawn.Where(d => d.Heading != null).Select(d => (d.Heading, d.Field.Name)).ToList();
            check(headings.SequenceEqual(Layout.Select(t => (t.Heading, t.Fields[0]))),
                "each of the window's tabs heads its rows: " + string.Join(", ", headings.Select(h => h.Heading)));
            // Unity Mod Manager's tooltip box is one line per line of text: broken at about 80 characters.
            var tooLong = drawn.Where(d => string.IsNullOrEmpty(d.Draw.Label) || d.Draw.Label.Length > 60 || string.IsNullOrEmpty(d.Draw.Tooltip)
                                           || d.Draw.Tooltip.Split('\n').Any(line => line.Length > 80)).ToList();
            check(tooLong.Count == 0, $"every row has a label of at most 60 characters (longest {drawn.Max(d => d.Draw.Label?.Length ?? 0)}) and a tooltip in lines of at most 80"
                + (tooLong.Count > 0 ? ": not " + string.Join(", ", tooLong.Select(d => d.Field.Name)) : ""));
            check(Chimney.All(name => drawn.Any(d => d.Field.Name == name && d.Draw.InvisibleOn == HandedOffRule))
                  && HostControlled.All(name => drawn.Any(d => d.Field.Name == name && d.Draw.InvisibleOn == HostOverrideRule))
                  && drawn.Where(d => !Chimney.Contains(d.Field.Name) && !HostControlled.Contains(d.Field.Name))
                      .All(d => d.Draw.VisibleOn == null && d.Draw.InvisibleOn == null),
                $"the chimney's eight hide under Stack Effects, all {HostControlled.Length} host-controlled gameplay/sim/upgrade rows hide while multiplayer host overrides are active, and all local rows stay visible");
            var heatDraw = drawn.Single(d => d.Field.Name == "HeatShimmer").Draw;
            check(heatDraw.Label == "Heat shimmer", $"Heat shimmer applies live without a restart label ('{heatDraw.Label}')");
            check(UpgradeRules.All(name => drawn.Any(d => d.Field.Name == name && d.Draw.Type == DrawType.ToggleGroup))
                  && drawn.Any(d => d.Field.Name == "UpgradeScope" && d.Draw.Type == DrawType.ToggleGroup),
                "the upgrade scope and the upgrade rules are on it, as choices");
            // The window by its own code: the fields each page's method names, in the order it draws them.
            var fields = new HashSet<string>(drawn.Select(d => d.Field.Name));
            var apart = Layout.Where(tab =>
            {
                var page = AccessTools.Method(typeof(SettingsMenu), tab.Heading);
                return page == null || !PatchProcessor.GetOriginalInstructions(page).Select(i => i.operand as string)
                    .Where(name => name != null && fields.Contains(name)).Distinct().SequenceEqual(tab.Fields);
            }).Select(tab => tab.Heading).ToList();
            check(SettingsMenu.Pages.SequenceEqual(Layout.Select(tab => tab.Heading.ToUpperInvariant())) && apart.Count == 0,
                "the settings window has the tablet's tabs, each with the same rows in the same order" + (apart.Count > 0 ? ": not " + string.Join(", ", apart) : ""));
            var row = SettingsText.Of("SmokeQuality");
            var restart = SettingsText.Of("RealisticInjectors");
            var glow = SettingsText.Of("AshpanGlow");
            check(row.Label == "Smoke quality" && !row.Restart && restart.Label == "Realistic injectors" && restart.Restart
                  && glow.Label == "Ashpan glow" && glow.Unit == "×" && glow.Min == 0f && glow.Max == 3f && glow.Precision == 1
                  && drawn.All(d => !SettingsText.Of(d.Field.Name).Help.Contains("\n"))
                  && drawn.Where(d => d.Draw.Type == DrawType.Slider || d.Field.Name == "ShovelfulMass").All(d => SettingsText.Of(d.Field.Name).Max > SettingsText.Of(d.Field.Name).Min),
                "the window reads each row's label, unit, restart mark, limits, and description from the tablet's");
            CheckDifficulty(check);
            check(OneTime.Concat(new[] { "Difficulty" }).All(name => typeof(Settings).GetField(name)?.GetCustomAttributes(typeof(XmlIgnoreAttribute), false).Length == 1),
                "the window's one-time give and renew switches, and the difficulty shown, are never saved");

            // The property the chimney's rule reads: an instance bool, as Unity Mod Manager's
            // #Property rule wants, following the hand-off, and not saved.
            var property = typeof(Settings).GetProperty(HandedOffRule.Split('|')[0].TrimStart('#'), BindingFlags.Instance | BindingFlags.Public);
            var handedOff = AccessTools.Property(typeof(StackEffectsLink), nameof(StackEffectsLink.HandedOff));
            var was = StackEffectsLink.HandedOff;
            try
            {
                var settings = new Settings();
                handedOff.SetValue(null, true);
                var on = property?.GetValue(settings) is bool a && a;
                handedOff.SetValue(null, false);
                var off = property?.GetValue(settings) is bool b && b;
                check(property != null && property.PropertyType == typeof(bool) && !property.CanWrite && on && !off,
                    "the chimney's rule reads an instance property that follows the hand-off");
            }
            finally
            {
                handedOff.SetValue(null, was);
            }

            // A change of upgrade rule refits the engines once, from the window or the tablet alike; other changes do not.
            var clinker = Core.FireTuning.Default.ClinkerTendency;
            try
            {
                var settings = new Settings();
                settings.OnChange();
                var version = RealisticFiring.Upgrades.Fittings.Version;
                settings.ClinkerTendency = 2f;
                settings.OnChange();
                var quiet = RealisticFiring.Upgrades.Fittings.Version == version;
                var refits = new List<int>();
                settings.UpgradeScope = Core.UpgradeScope.PerLocomotive;
                settings.OnChange();
                settings.OnChange();
                refits.Add(RealisticFiring.Upgrades.Fittings.Version - version);
                foreach (var name in UpgradeRules)
                {
                    var field = typeof(Settings).GetField(name);
                    field.SetValue(settings, RealisticFiring.Upgrades.UpgradeRule.NeverFitted);
                    settings.OnChange();
                    settings.OnChange();
                    refits.Add(RealisticFiring.Upgrades.Fittings.Version - version);
                }
                check(quiet && refits.SequenceEqual(Enumerable.Range(1, UpgradeRules.Length + 1)),
                    $"OnChange refits the engines once for UpgradeScope and each changed upgrade rule and not for other settings ({string.Join(", ", refits)})");
                var loaded = new Settings { BrickArch = RealisticFiring.Upgrades.UpgradeRule.NeverFitted };
                version = RealisticFiring.Upgrades.Fittings.Version;
                loaded.OnChange();
                check(RealisticFiring.Upgrades.Fittings.Version == version, "the first OnChange, at load, only notes the rules");
            }
            finally
            {
                Core.FireTuning.Default.ClinkerTendency = clinker;
            }

            // An older Settings.xml loads whole into the new order; the one-time switches it kept are not read, nor written.
            var serializer = new XmlSerializer(typeof(Settings));
            Settings old;
            using (var reader = new StringReader(OldOrder))
                old = (Settings)serializer.Deserialize(reader);
            bool Kept(Settings s) => !s.ReplaceStockFireboxes && !s.RealisticInjectors && s.BoilerWaterQuality == Core.FeedWaterQuality.Bad
                && s.ClinkerTendency == 2.5f && s.SteamVentVolume == 0.5f && s.SmokeQuality.ToString() == "Low"
                && s.FireboxQuality == Core.FireboxQuality.Low && s.SmokeSeason.ToString() == "Winter"
                && s.SteamVisibility == 1f && s.WindStrength == 1f
                && s.ShovelfulMass == 4.5f && s.Aim == ShovelAim.Grate && s.OpenSettingsKey.keyCode == KeyCode.F9
                && s.GrateLeverSensitivity == 0.5f && !s.ShowOverlay && s.HostHidesHud && s.OverlayPage == 2 && !s.ShowZonedCoalBed
                && !s.StokerJams && s.BrickArch == RealisticFiring.Upgrades.UpgradeRule.NeverFitted
                && s.OverFireJets == RealisticFiring.Upgrades.UpgradeRule.AlwaysFitted
                && s.S282Stoker == RealisticFiring.Upgrades.UpgradeRule.BuyInCareer
                && s.S282Booster == RealisticFiring.Upgrades.UpgradeRule.NeverFitted && s.UpgradeScope == Core.UpgradeScope.FleetWide && s.LogCoalDeliveries
                && s.KeysVersion == 1 && s.DefaultsVersion == 3;
            check(Kept(old) && !old.GiveFireIron && !old.GiveFiringTablet && !old.GiveFiringManual && !old.GiveFiringChecklists && !old.GiveWoodCrate && !old.GiveRagTin && !old.ShowAddedControls && !old.RenewBoilerNow,
                "a Settings.xml in 1.23.0's order loads every value; the give, spotlight, and renew switches it kept on are not read");
            check(old.StokerJetVolume == 1f, "older settings preserve the stoker jet volume relative to other steam vents");
            old.StokerJetVolume = 0f;
            string saved;
            using (var writer = new StringWriter())
            {
                serializer.Serialize(writer, old);
                saved = writer.ToString();
            }
            Settings again;
            using (var reader = new StringReader(saved))
                again = (Settings)serializer.Deserialize(reader);
            check(again.StokerJetVolume == 0f && again.SteamVentVolume == 0.5f, "muting stoker jets keeps the other steam volumes on reload");
            check(Kept(again) && OneTime.Concat(new[] { "Difficulty" }).All(name => !saved.Contains("<" + name)) && !saved.Contains("ChimneyHandedOff") && !saved.Contains("HostOverridesActive") && !saved.Contains("appliedRules") && !saved.Contains("FireboxQualityValue"),
                "saved again and loaded, it keeps every value, and writes no one-time switch, hand-off, host-override, or serialization shim property");
            check(old.LocalSmokeLighting, "older settings enable firebox and yard lighting on smoke");
            old.LocalSmokeLighting = false;
            old.SteamVisibility = 1.7f;
            old.WindStrength = 0.3f;
            string customPlume;
            using (var writer = new StringWriter())
            {
                serializer.Serialize(writer, old);
                customPlume = writer.ToString();
            }
            using (var reader = new StringReader(customPlume))
            {
                var roundTripped = (Settings)serializer.Deserialize(reader);
                check(!roundTripped.LocalSmokeLighting, "smoke lighting can be switched off and stays off on reload");
                check(Math.Abs(roundTripped.SteamVisibility - 1.7f) < 1e-5f && Math.Abs(roundTripped.WindStrength - 0.3f) < 1e-5f,
                    $"non-default SteamVisibility ({roundTripped.SteamVisibility:F1}) and WindStrength ({roundTripped.WindStrength:F1}) round-trip cleanly");
            }
        }

        /// <summary>The difficulty as a choice, on the tablet as in the window: a field set, then OnChange.</summary>
        private static void CheckDifficulty(Action<bool, string> check)
        {
            var clinker = Core.FireTuning.Default.ClinkerTendency;
            var was = Main.Settings;
            try
            {
                Main.ClearHostSession();
                var settings = new Settings();
                void Pick(DifficultyPreset preset)
                {
                    settings.Difficulty = preset;
                    settings.OnChange();
                }
                settings.OnChange();
                var asItComes = settings.Difficulty == DifficultyPreset.Standard && settings.IsStandard;
                Pick(DifficultyPreset.Relaxed);
                var relaxed = settings.Difficulty == DifficultyPreset.Relaxed && settings.IsRelaxed;
                // Its button pressed again, as the window does it: the displays turned off since come back.
                settings.ShowOverlay = settings.ShowFiremanStatus = false;
                settings.OnChange();
                var stillRelaxed = settings.Difficulty == DifficultyPreset.Relaxed && !settings.ShowOverlay;
                settings.ApplyDifficulty(settings.Difficulty);
                var again = stillRelaxed && settings.ShowOverlay && settings.ShowFiremanStatus && settings.IsRelaxed;
                settings.RainWetsCoal = true;
                settings.OnChange();
                var mixed = settings.Difficulty == DifficultyPreset.OwnMix && settings.RainWetsCoal && !settings.InjectorTechniqueAndHeat;
                Pick(DifficultyPreset.Standard);
                var standard = settings.Difficulty == DifficultyPreset.Standard && settings.IsStandard;
                Pick(DifficultyPreset.OwnMix);
                var nothing = settings.Difficulty == DifficultyPreset.Standard && settings.IsStandard;
                var loaded = new Settings { RainWetsCoal = false };
                loaded.OnChange();
                var kept = loaded.Difficulty == DifficultyPreset.OwnMix && !loaded.RainWetsCoal && loaded.InjectorTechniqueAndHeat;
                Main.Settings = settings;
                Main.ApplyHostSession(new Core.HostGameplaySettings(Core.SessionFlags.AllMask, Core.LiveSettingsFlags.AllMask, 6f));
                Pick(DifficultyPreset.Relaxed);
                var guest = settings.Difficulty == DifficultyPreset.Standard && settings.IsStandard;
                check(asItComes && relaxed && again && mixed && standard && nothing && kept && guest,
                    "the difficulty picked applies its preset, and again when pressed again, shows a player's own mix as such and leaves it alone at load, and does nothing while a host's counts"
                    + $" ({asItComes}, {relaxed}, {again}, {mixed}, {standard}, {nothing}, {kept}, {guest})");
            }
            finally
            {
                Main.ClearHostSession();
                Main.Settings = was;
                Core.FireTuning.Default.ClinkerTendency = clinker;
            }
        }

        /// <summary>The Comms Tablet's own reader (its ModSettingsLink.Walk), from its assembly: the rows it shows, with and without the hand-off.</summary>
        internal static void CheckWithHost(Assembly host, Action<bool, string> check)
        {
            var link = host.GetType("CommsTablet.Tablet.ModSettingsLink", false);
            var rowType = host.GetType("CommsTablet.Tablet.SettingRow", false);
            var walk = link?.GetMethod("Walk", BindingFlags.NonPublic | BindingFlags.Static);
            if (walk == null || rowType == null || walk.GetParameters().Length != 7)
            {
                Console.WriteLine("skip the Comms Tablet named has no settings reader of the form checked (ModSettingsLink.Walk); name a build from its ninth slice on");
                return;
            }
            List<(string Kind, string Label, string Field)> Rows(bool chimneyHandedOff, bool hostOverrides = false)
            {
                var handedOff = AccessTools.Property(typeof(StackEffectsLink), nameof(StackEffectsLink.HandedOff));
                var was = StackEffectsLink.HandedOff;
                var wasSettings = Main.Settings;
                try
                {
                    handedOff.SetValue(null, chimneyHandedOff);
                    if (hostOverrides)
                    {
                        Main.Settings = new Settings();
                        Main.ApplyHostSession(new Core.HostGameplaySettings(Core.SessionFlags.AllMask, Core.LiveSettingsFlags.AllMask, 6f));
                    }
                    else
                    {
                        Main.ClearHostSession();
                    }
                    var rows = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(rowType));
                    walk.Invoke(null, new object[] { new Settings(), typeof(Settings), DrawFieldMask.OnlyDrawAttr, null, rows, null, 0 });
                    return rows.Cast<object>().Select(r => (rowType.GetField("Kind", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r).ToString(),
                        (string)rowType.GetField("Label", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r),
                        (rowType.GetField("Field", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r) as FieldInfo)?.Name)).ToList();
                }
                finally
                {
                    Main.ClearHostSession();
                    Main.Settings = wasSettings;
                    handedOff.SetValue(null, was);
                }
            }
            var alone = Rows(false);
            var beside = Rows(true);
            var asGuest = Rows(false, hostOverrides: true);
            string Count(List<(string Kind, string Label, string Field)> rows) =>
                string.Join(", ", rows.GroupBy(r => r.Kind).Select(g => $"{g.Count()} {g.Key}"));
            var expected = Layout.SelectMany(t => new[] { t.Heading }.Concat(t.Fields)).ToList();
            check(alone.Select(r => r.Kind == "Heading" ? r.Label : r.Field).SequenceEqual(expected),
                $"the Comms Tablet reads the window's tabs and rows, in order ({Count(alone)})");
            check(beside.Select(r => r.Kind == "Heading" ? r.Label : r.Field).SequenceEqual(expected.Where(e => !Chimney.Contains(e))),
                $"with Realistic Stack Effects drawing the chimneys, it leaves out the chimney's eight ({Count(beside)})");
            var expectedGuest = Layout
                .Select(t => (t.Heading, Fields: t.Fields.Where(f => !HostControlled.Contains(f)).ToArray()))
                .Where(t => t.Fields.Length > 0)
                .SelectMany(t => new[] { t.Heading }.Concat(t.Fields))
                .ToList();
            check(asGuest.Select(r => r.Kind == "Heading" ? r.Label : r.Field).SequenceEqual(expectedGuest),
                $"while multiplayer host overrides are active, the Comms Tablet hides every host-controlled row and keeps headings on all remaining local sections ({Count(asGuest)})");
            check(alone.Where(r => UpgradeRules.Contains(r.Field)).All(r => r.Kind == "Choice") && alone.Count(r => UpgradeRules.Contains(r.Field)) == UpgradeRules.Length,
                "and offers the upgrade rules as choices");
        }

        private static IEnumerable<(string Heading, FieldInfo Field, DrawAttribute Draw)> Drawn()
        {
            foreach (var field in typeof(Settings).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var draw = field.GetCustomAttributes(typeof(DrawAttribute), false).OfType<DrawAttribute>().LastOrDefault();
                if (draw == null || draw.Type == DrawType.Ignore)
                    continue;
                var header = field.GetCustomAttributes(typeof(HeaderAttribute), false).OfType<HeaderAttribute>().FirstOrDefault();
                yield return (header?.header, field, draw);
            }
        }
    }
}
