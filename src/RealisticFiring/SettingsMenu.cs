using System;
using System.Globalization;
using RealisticFiring.Visuals;
using RealisticStackEffects.Core;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticFiring
{
    /// <summary>
    /// The player's settings, grouped without changing their saved fields. Its
    /// tabs and rows are also the Comms Tablet's Settings app's, which reads
    /// them from <see cref="Settings"/>: a row moved here moves there too.
    /// </summary>
    internal sealed class SettingsMenu
    {
        internal static readonly string[] Pages = { "GENERAL", "DISPLAY", "FIRING", "BOILER", "ENGINE", "UPGRADES", "SOUND", "KEYS" };
        private static readonly string[] Difficulties = { "Relaxed", "Standard", "Own mix" };
#if !PUBLIC_RELEASE
        private static readonly string[] UnitChoices = Enum.GetNames(typeof(Core.UnitMode));
#endif
        private static readonly string[] Quality = { "High", "Low" };
        private static readonly string[] UpgradeScopeChoices = { "Fleet-wide", "Per locomotive" };
        private static readonly string[] UpgradeChoices = { "Buy in career", "Always fitted", "Never fitted" };
        private static readonly string[] SmokeChoices = { "High", "Medium", "Low", "Auto" };
        private static readonly string[] Seasons = { "Summer", "Spring / autumn", "Winter" };
        private static readonly string[] Water = { "Good", "Average", "Bad" };
        private static readonly string[] Aim = { "Keypad", "Grate", "Full keypad" };

        private int page, nextPage, columns = Pages.Length;
        private bool hostLocked, hostFittingsKnown;
        private float width = 700f;
        private GUISkin skin;
        private float uiScale;
        private GUIStyle title, subtitle, heading, label, help, value, badge, card, button, selected, slider, thumb;

        public void Draw(Settings settings, bool stackHandedOff)
        {
            Styles();
            // Keep one hierarchy from Layout through Repaint. Switching it
            // while painting a resized window makes GUILayout read stale groups.
            if (Event.current.type == EventType.Layout)
            {
                page = nextPage;
                columns = width < Pixels(680f) ? 4 : Pages.Length;
                hostLocked = Main.HostOverridesActive;
                hostFittingsKnown = RealisticFiring.Upgrades.Fittings.HostPerLocomotive.HasValue;
            }
            var measure = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint && measure.width > 0f)
                width = measure.width;

            GUILayout.Space(Pixels(8f));
            GUILayout.Label("REALISTIC FIRING", title);
            GUILayout.Label("Fire, water, and steam", subtitle);
            GUILayout.Space(Pixels(14f));
            for (var start = 0; start < Pages.Length; start += columns)
            {
                GUILayout.BeginHorizontal();
                for (var i = start; i < Math.Min(start + columns, Pages.Length); i++)
                    if (GUILayout.Button(Pages[i], page == i ? selected : button, GUILayout.MinWidth(0f), GUILayout.Height(Pixels(32f))))
                    {
                        nextPage = i;
                        GUI.FocusControl(null);
                    }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(Pixels(12f));
            if (hostLocked)
            {
                GUILayout.Label("In multiplayer: the host's gameplay settings apply for this session (your saved settings are unchanged).", help);
                GUILayout.Space(Pixels(8f));
            }

            switch (page)
            {
                case 0: General(settings); break;
                case 1: Display(settings, stackHandedOff); break;
                case 2: Firing(settings); break;
                case 3: Boiler(settings); break;
                case 4: Engine(settings); break;
                case 5: Upgrades(settings); break;
                case 6: Sound(settings); break;
                case 7: Keys(settings); break;
            }
            GUILayout.Space(Pixels(4f));
            GUILayout.Label("Restart = applies after restarting the game. Use Unity Mod Manager's Save button to keep your changes.", help);
            GUILayout.Space(Pixels(8f));
            if (GUI.changed)
                settings.OnChange();
        }

        private void General(Settings s)
        {
            Begin("DIFFICULTY", hostLocked ? "In multiplayer the host's difficulty applies; yours is kept."
                : s.IsRelaxedWithWood ? "Relaxed, but the coal is lit with wood and a rag. Pick Relaxed again to light it straight from the lighter."
                : "One click sets several options.");
            var enabled = GUI.enabled;
            GUI.enabled = enabled && !hostLocked;
            // The one shown, pressed again: its options are set anew, as the displays may have been turned off since.
            if (Choice(nameof(s.Difficulty), ref s.Difficulty, Difficulties) is int again && again == (int)s.Difficulty)
                s.ApplyDifficulty(s.Difficulty);
            GUI.enabled = enabled;
            End();

#if !PUBLIC_RELEASE
            Begin("UNITS", "Cab gauges, hover text and the Firing app.");
            Choice(nameof(s.Units), ref s.Units, UnitChoices);
            End();
#endif

            Begin("ON-SCREEN DISPLAYS", "The firing tablet works independently of the optional overlay.");
            GUI.enabled = enabled && !HudPolicy.Hidden;
            Toggle(nameof(s.ShowOverlay), ref s.ShowOverlay);
            Toggle(nameof(s.ShowFiremanStatus), ref s.ShowFiremanStatus);
            GUI.enabled = enabled;
            Toggle(nameof(s.ShowValveText), ref s.ShowValveText);
            if (HudPolicy.Hidden)
                Note("This host requires cab instruments. RF's on-screen displays and aiming helpers are hidden; your own preferences are kept.");
            GUI.enabled = enabled && !Net.IsGuest;
            Toggle(nameof(s.HostHidesHud), ref s.HostHidesHud);
            GUI.enabled = enabled && !HudPolicy.Hidden;
            if (!Visuals.CabControlSpotlight.Supported)
                Note("Show added controls: desktop only (floating screen labels are not visible in VR).");
            else if (Action("Show added controls", "Briefly highlights every cab control added or reworked by Realistic Firing on the current locomotive (~10 s; press again to hide)."))
                s.ShowAddedControls = true;
            GUI.enabled = enabled;
            End();

            Begin("EQUIPMENT", "Place an item in front of you in a loaded game.");
            // Merged into the Comms Tablet, the firing tablet is retired and not given.
            if (CommsTabletLink.MergedLately)
                Note(CommsTabletLink.RetiredNotice + ".");
            else if (Action("Give firing tablet", "Hold it to read the engine, or fit it to a large gadget mount."))
                s.GiveFiringTablet = true;
            s.GiveFireIron |= Action(EquipmentActions.FireIron);
            s.GiveWoodCrate |= Action(EquipmentActions.WoodCrate);
            s.GiveRagTin |= Action(EquipmentActions.RagTin);
            s.GiveFiringManual |= Action(EquipmentActions.Manual);
            s.GiveFiringChecklists |= Action(EquipmentActions.Checklists);
            End();

            Begin("RECOVERY", "For the locomotive you are on.");
            s.RenewBoilerNow |= Action(EquipmentActions.Renew);
            End();

            Begin("BUG REPORT", "Paste it into your report, and attach Player.log from %USERPROFILE%\\AppData\\LocalLow\\Altfuture\\Derail Valley before you start the game again.");
            if (Action("Copy bug report", "Copies the versions, your changed settings, the engine, this session's errors, and your list of mods."))
                GUIUtility.systemCopyBuffer = BugReport.Text();
            End();
        }

        private void Display(Settings s, bool stackHandedOff)
        {
            Begin("FIREBOX & CABS", "Balance detail against performance.");
            Toggle(nameof(s.ShowZonedCoalBed), ref s.ShowZonedCoalBed);
            Choice(nameof(s.FireboxQuality), ref s.FireboxQuality, Quality);
            Slider(nameof(s.AshpanGlow), ref s.AshpanGlow);
            var cabs = (float)Mathf.Clamp(s.NearbyCabs, 0, Settings.MaxNearbyCabs);
            Slider(nameof(s.NearbyCabs), ref cabs);
            s.NearbyCabs = (int)cabs;
            End();

            Begin("CHIMNEY", stackHandedOff
                ? "Managed by Realistic Stack Effects. Use that mod's settings in Unity Mod Manager."
                : "Smoke, steam, and heat above the stack.");
            var enabled = GUI.enabled;
            GUI.enabled = enabled && !stackHandedOff;
            Choice(nameof(s.SmokeQuality), ref s.SmokeQuality, SmokeChoices);
            Choice(nameof(s.SmokeSeason), ref s.SmokeSeason, Seasons);
            s.SteamVisibility = PlumeSettings.ClampSteamVisibility(s.SteamVisibility);
            Slider(nameof(s.SteamVisibility), ref s.SteamVisibility);
            s.WindStrength = PlumeSettings.ClampWindStrength(s.WindStrength);
            Slider(nameof(s.WindStrength), ref s.WindStrength);
            Toggle(nameof(s.HeatShimmer), ref s.HeatShimmer);
            Toggle(nameof(s.LocalSmokeLighting), ref s.LocalSmokeLighting);
            Toggle(nameof(s.RealisticSmoke), ref s.RealisticSmoke);
            Toggle(nameof(s.CustomSmokeEffects), ref s.CustomSmokeEffects);
            Toggle(nameof(s.EngineSteam), ref s.EngineSteam);
            GUI.enabled = enabled;
            End();
        }

        private void Firing(Settings s)
        {
            Begin("SHOVEL & GRATE", "Choose your aim, how much you throw, and how finely the grate lever responds.");
            Toggle(nameof(s.AimShovelThroughDoor), ref s.AimShovelThroughDoor);
            Choice(nameof(s.Aim), ref s.Aim, Aim);
            var enabled = GUI.enabled;
            GUI.enabled = enabled && !HudPolicy.Hidden;
            Toggle(nameof(s.ShowAimLabel), ref s.ShowAimLabel);
            Toggle(nameof(s.ShowAimKeypad), ref s.ShowAimKeypad);
            GUI.enabled = enabled;
            if (hostLocked)
                Hosts(nameof(s.ShovelfulMass), Main.EffectiveShovelful.ToString("F1", CultureInfo.InvariantCulture) + " kg");
            else
            {
                var largest = s.Shovelful;
                Slider(nameof(s.ShovelfulMass), ref largest);
                // A new largest: the wheel starts again from a full shovel.
                if (largest != s.Shovelful)
                    s.ScoopMass = 0f;
                s.ShovelfulMass = largest;
            }
            Toggle(nameof(s.StartupShovelBoost), ref s.StartupShovelBoost, Main.EffectiveStartupShovelBoost);
            Slider(nameof(s.GrateLeverSensitivity), ref s.GrateLeverSensitivity);
            End();

            Begin("COAL FIRE", "How you build and maintain the fire.");
            Toggle(nameof(s.ReplaceStockFireboxes), ref s.ReplaceStockFireboxes, Main.Session.RealisticFireboxes);
            Toggle(nameof(s.LighterLightsCoal), ref s.LighterLightsCoal, LighterRule.LightsCoal);
            HostedToggle(nameof(s.RainWetsCoal), ref s.RainWetsCoal);
            if (!Hosts(nameof(s.ClinkerTendency)))
                Slider(nameof(s.ClinkerTendency), ref s.ClinkerTendency);
            End();

            Begin("CABOOSE", "Warmth at the back of the train.");
            Toggle(nameof(s.CabooseStove), ref s.CabooseStove, Main.EffectiveCabooseStove);
            End();
        }

        private void Boiler(Settings s)
        {
            Begin("INJECTORS", "Live-steam feed and its cab controls.");
            Toggle(nameof(s.RealisticInjectors), ref s.RealisticInjectors, Main.Session.RealisticInjectors);
            HostedToggle(nameof(s.InjectorTechniqueAndHeat), ref s.InjectorTechniqueAndHeat);
            Toggle(nameof(s.SeparateInjectorSteamValve), ref s.SeparateInjectorSteamValve, Main.Session.InjectorSteamValves);
            End();

            Begin("WATER", "What the boiler is fed.");
            HostedToggle(nameof(s.BoilerWaterImpurities), ref s.BoilerWaterImpurities);
            if (!Hosts(nameof(s.BoilerWaterQuality)))
                Choice(nameof(s.BoilerWaterQuality), ref s.BoilerWaterQuality, Water);
            if (!Hosts(nameof(s.BoilerWaterPace)))
                Slider(nameof(s.BoilerWaterPace), ref s.BoilerWaterPace);
            End();

            Begin("PROTECTION & CARE", "Keep the crown sheet covered and the steel sound.");
            Toggle(nameof(s.FusiblePlugs), ref s.FusiblePlugs, Main.Session.FusiblePlugs);
            Toggle(nameof(s.HotWaterAtEveryStand), ref s.HotWaterAtEveryStand, Main.Session.HotWaterStands);
            HostedToggle(nameof(s.BoilerThermalShock), ref s.BoilerThermalShock);
            HostedToggle(nameof(s.SuperheaterCare), ref s.SuperheaterCare);
            End();
        }

        private void Engine(Settings s)
        {
            Begin("MECHANICAL STOKER", "On every engine that has one.");
            Toggle(nameof(s.ShowStokerJetValves), ref s.ShowStokerJetValves);
            Toggle(nameof(s.StokerJams), ref s.StokerJams, Main.Session.StokerJams);
            End();

            Begin("CYLINDERS", "How the steam does its work.");
            Toggle(nameof(s.RealisticCylinders), ref s.RealisticCylinders, Main.EffectiveRealisticCylinders);
            HostedToggle(nameof(s.CylinderWear), ref s.CylinderWear);
            End();

            Begin("CUSTOM ENGINES", "Prototype equipment on other makers' locomotives.");
            Toggle(nameof(s.UnlistedLocomotives), ref s.UnlistedLocomotives, Main.Session.UnlistedEngines);
            Toggle(nameof(s.RealisticOilBurners), ref s.RealisticOilBurners, Main.Session.RealisticOilBurners);
            Toggle(nameof(s.FitBoosters), ref s.FitBoosters, Main.Session.FitBoosters);
            Toggle(nameof(s.FitFeedPumps), ref s.FitFeedPumps, Main.Session.FitFeedPumps);
            End();
        }

        private void Upgrades(Settings s)
        {
            if (hostLocked)
            {
                Begin("HOST UPGRADES",
                    "In multiplayer, fitted upgrades follow the host's career purchases and rules (your saved upgrade rules are unchanged and apply again when you leave).");
                if (hostFittingsKnown)
                {
                    var perLoco = RealisticFiring.Upgrades.Fittings.HostPerLocomotive == true;
                    Hosts(nameof(s.UpgradeScope), UpgradeScopeChoices[(int)(perLoco ? Core.UpgradeScope.PerLocomotive : Core.UpgradeScope.FleetWide)]);
                    Note(perLoco
                        ? "The host manages upgrades per locomotive; each spawned engine uses the host's fittings for that locomotive."
                        : "The host manages upgrades fleet-wide; every eligible engine uses the host's current fleet fittings.");
                }
                else
                    Note("Waiting for host fittings...");
                End();
                return;
            }

            // A changed rule refits the engines through Settings.OnChange, run in Draw on any change.
            Begin("SCOPE", "Whether career upgrades fit every eligible locomotive or one at a time.");
            Choice(nameof(s.UpgradeScope), ref s.UpgradeScope, UpgradeScopeChoices);
            End();

            Begin("FIREBOX & DOOR", "Fittings the stock engines start without in a career.");
            Rule(nameof(s.BrickArch), ref s.BrickArch);
            Rule(nameof(s.OverFireJets), ref s.OverFireJets);
            Rule(nameof(s.AutomaticFireDoor), ref s.AutomaticFireDoor);
            End();

            Begin("DRIFTING FITTINGS", "Cylinder relief and lubrication when drifting with the throttle shut.");
            Rule(nameof(s.SniftingValves), ref s.SniftingValves);
            Rule(nameof(s.DriftingValve), ref s.DriftingValve);
            Rule(nameof(s.ByPassValves), ref s.ByPassValves);
            End();

            Begin("S282 FITTINGS", "Heavy fittings for the stock S282.");
            Rule(nameof(s.S282Stoker), ref s.S282Stoker);
            Rule(nameof(s.S282FeedPump), ref s.S282FeedPump);
            Rule(nameof(s.S282Booster), ref s.S282Booster);
            Rule(nameof(s.S282TwoPersonCab), ref s.S282TwoPersonCab);
            Rule(nameof(s.S282SecondAirPump), ref s.S282SecondAirPump);
            End();

            Begin("OIL CONVERSIONS", "Burn oil in place of coal.");
            Rule(nameof(s.S282OilBurner), ref s.S282OilBurner);
            Rule(nameof(s.S060OilBurner), ref s.S060OilBurner);
            End();

            Begin("CAB", "Instruments in the stock cabs.");
            Rule(nameof(s.Speedometer), ref s.Speedometer);
            End();
        }

        private void Sound(Settings s)
        {
            Begin("CHUFFS", "How the chimney's beats sound.");
            Toggle(nameof(s.RealisticChuffs), ref s.RealisticChuffs);
            Slider(nameof(s.ChuffVolume), ref s.ChuffVolume);
            End();

            Begin("VOLUME", "Adjust individual effects.");
            Slider(nameof(s.OilBurnerVolume), ref s.OilBurnerVolume);
            Slider(nameof(s.FeedPumpVolume), ref s.FeedPumpVolume);
            Slider(nameof(s.LowWaterAlarmVolume), ref s.LowWaterAlarmVolume);
            Slider(nameof(s.SteamVentVolume), ref s.SteamVentVolume);
            Slider(nameof(s.StokerJetVolume), ref s.StokerJetVolume);
            Slider(nameof(s.BlowdownVolume), ref s.BlowdownVolume);
            End();
        }

        private void Keys(Settings s)
        {
            Begin("KEY BINDINGS", "Click a key to rebind it. The hand pump works while its key is held.");
            Key(nameof(s.OpenSettingsKey), ref s.OpenSettingsKey);
            Key(nameof(s.HandPumpKey), ref s.HandPumpKey);
            Key(nameof(s.ShakeGrateKey), ref s.ShakeGrateKey);
            Key(nameof(s.ToggleOverlayKey), ref s.ToggleOverlayKey);
            Key(nameof(s.FiremanKey), ref s.FiremanKey);
            Key(nameof(s.ShowControlsKey), ref s.ShowControlsKey);
            End();

            Begin("FIREMAN'S ORDERS BY KEY", "Unbound until you bind them. Ctrl, Shift, or Alt may go with a key (Alt+1, say). They order the fireman on your engine.");
            Key(nameof(s.FiremanOffKey), ref s.FiremanOffKey);
            Key(nameof(s.FiremanKeepAliveKey), ref s.FiremanKeepAliveKey);
            Key(nameof(s.FiremanShuntingKey), ref s.FiremanShuntingKey);
            Key(nameof(s.FiremanRoadKey), ref s.FiremanRoadKey);
            Key(nameof(s.FiremanNextKey), ref s.FiremanNextKey);
            Key(nameof(s.FiremanHeavyAheadKey), ref s.FiremanHeavyAheadKey);
            Key(nameof(s.FiremanEasingOffKey), ref s.FiremanEasingOffKey);
            End();
        }

        private void Begin(string name, string description)
        {
            GUILayout.BeginVertical(card);
            GUILayout.Label(name, heading);
            GUILayout.Label(description, help);
            GUILayout.Space(Pixels(8f));
        }

        private static void End()
        {
            GUILayout.EndVertical();
            GUILayout.Space(Pixels(10f));
        }

        // Each row is named by its field, and takes its label, limits and description from there.

        private void Name(SettingsText row, bool hosts = false)
        {
            GUILayout.Label(row.Label, label, GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
            if (row.Restart && !hosts)
                GUILayout.Label("Restart", badge, GUILayout.Width(Pixels(70f)));
        }

        private void Note(string text)
        {
            GUILayout.Label(text, help);
            GUILayout.Space(Pixels(12f));
        }

        /// <summary>
        /// A host's setting, shown as its row for a guest: its value there, or
        /// that it is the host's when a guest is not told. False, and nothing
        /// drawn, for a player whose own setting counts.
        /// </summary>
        private bool Hosts(string field, string there = null)
        {
            if (!hostLocked)
                return false;
            var row = SettingsText.Of(field);
            GUILayout.BeginHorizontal();
            Name(row, hosts: true);
            GUILayout.Label(there != null ? "Host: " + there : "Host's", value, GUILayout.Width(Pixels(130f)));
            GUILayout.EndHorizontal();
            Note(row.Help);
            return true;
        }

        private void HostedToggle(string field, ref bool current)
        {
            if (!Hosts(field))
                Toggle(field, ref current);
        }

        private void Toggle(string field, ref bool current, bool there)
        {
            if (!Hosts(field, there ? "ON" : "OFF"))
                Toggle(field, ref current);
        }

        private void Toggle(string field, ref bool current)
        {
            var row = SettingsText.Of(field);
            GUILayout.BeginHorizontal();
            Name(row);
            current = GUILayout.Toggle(current, current ? "ON" : "OFF", current ? selected : button, GUILayout.Width(Pixels(68f)), GUILayout.Height(Pixels(28f)));
            GUILayout.EndHorizontal();
            Note(row.Help);
        }

        private void Rule(string field, ref RealisticFiring.Upgrades.UpgradeRule current) => Choice(field, ref current, UpgradeChoices);

        /// <summary>A row of choices. The one already chosen when it is pressed again; null otherwise.</summary>
        private int? Choice<T>(string field, ref T current, string[] choices) where T : struct, Enum
        {
            var row = SettingsText.Of(field);
            GUILayout.Label(row.Label, label);
            var was = Convert.ToInt32(current);
            var index = was;
            int? again = null;
            GUILayout.BeginHorizontal();
            for (var i = 0; i < choices.Length; i++)
                if (GUILayout.Toggle(was == i, choices[i], was == i ? selected : button, GUILayout.Height(Pixels(28f))) != (was == i))
                {
                    index = i;
                    if (was == i)
                        again = i;
                }
            GUILayout.EndHorizontal();
            Note(row.Help);
            current = (T)Enum.ToObject(typeof(T), index);
            return again;
        }

        private void Slider(string field, ref float current)
        {
            var row = SettingsText.Of(field);
            GUILayout.BeginHorizontal();
            Name(row);
            GUILayout.Label(current.ToString("F" + row.Precision, CultureInfo.InvariantCulture) + " " + row.Unit, value, GUILayout.Width(Pixels(84f)));
            GUILayout.EndHorizontal();
            var next = GUILayout.HorizontalSlider(current, row.Min, row.Max, slider, thumb, GUILayout.Height(Pixels(22f)));
            Note(row.Help);
            current = (float)Math.Round(next, row.Precision);
        }

        private void Key(string field, ref KeyBinding binding)
        {
            var name = SettingsText.Of(field).Label;
            binding = binding ?? new KeyBinding();
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, label, GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
            UnityModManager.UI.DrawKeybindingSmart(binding, name, button, GUILayout.Width(Pixels(140f)), GUILayout.Height(Pixels(30f)));
            GUILayout.EndHorizontal();
            GUILayout.Space(Pixels(6f));
        }

        private bool Action(int action) => Action(EquipmentActions.Labels[action], EquipmentActions.Help[action]);

        private bool Action(string name, string description)
        {
            var pressed = GUILayout.Button(name, button, GUILayout.Height(Pixels(32f)));
            GUILayout.Label(description, help);
            GUILayout.Space(Pixels(10f));
            return pressed;
        }

        private void Styles()
        {
            if (skin == GUI.skin && Mathf.Approximately(uiScale, Pixels(1f)) && card != null && card.normal.background != null)
                return;
            skin = GUI.skin;
            uiScale = Pixels(1f);
            title = Text(24, OverlayArt.Cream, FontStyle.Bold);
            subtitle = Text(13, OverlayArt.Soft);
            heading = Text(14, OverlayArt.Brass, FontStyle.Bold);
            label = Text(14, OverlayArt.Cream);
            help = Text(12, OverlayArt.Soft);
            value = Text(14, OverlayArt.Brass, FontStyle.Bold);
            value.alignment = TextAnchor.MiddleRight;
            badge = Text(11, OverlayArt.Soft);
            badge.alignment = TextAnchor.MiddleCenter;
            card = new GUIStyle { normal = { background = OverlayArt.Panel }, border = Insets(10, 10, 10, 10), padding = Insets(18, 18, 16, 8) };
            button = new GUIStyle(skin.button)
            {
                fontSize = Pixels(12), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                padding = Insets(8, 8, 4, 4), margin = Insets(2, 2, 2, 2), border = Insets(5, 5, 5, 5),
                normal = { background = OverlayArt.PlateOff, textColor = OverlayArt.Soft },
                hover = { background = OverlayArt.PlateOn, textColor = OverlayArt.Cream },
                active = { background = OverlayArt.PlateOn, textColor = OverlayArt.Cream },
                onNormal = { background = OverlayArt.PlateOn, textColor = OverlayArt.Cream },
                onHover = { background = OverlayArt.PlateOn, textColor = OverlayArt.Cream },
                onActive = { background = OverlayArt.PlateOn, textColor = OverlayArt.Cream },
            };
            selected = new GUIStyle(button) { normal = { background = OverlayArt.PlateOn, textColor = OverlayArt.Cream } };
            slider = new GUIStyle(skin.horizontalSlider) { normal = { background = OverlayArt.PlateOff }, border = Insets(3, 3, 3, 3), fixedHeight = Pixels(8f), margin = Insets(4, 4, 8, 8) };
            thumb = new GUIStyle(skin.horizontalSliderThumb)
            {
                normal = { background = OverlayArt.PlateOn }, hover = { background = OverlayArt.PlateOn }, active = { background = OverlayArt.PlateOn },
                border = Insets(4, 4, 4, 4), fixedWidth = Pixels(16f), fixedHeight = Pixels(22f),
            };
        }

        private static float Pixels(float pixels) => UnityModManager.UI.Scale(pixels);
        private static int Pixels(int pixels) => UnityModManager.UI.Scale(pixels);
        private static RectOffset Insets(int left, int right, int top, int bottom) => new RectOffset(Pixels(left), Pixels(right), Pixels(top), Pixels(bottom));

        private GUIStyle Text(int size, Color color, FontStyle weight = FontStyle.Normal) => new GUIStyle(skin.label)
        {
            fontSize = Pixels(size), fontStyle = weight, wordWrap = true, alignment = TextAnchor.MiddleLeft,
            margin = Insets(2, 2, 2, 2), padding = Insets(0, 0, 1, 1), normal = { textColor = color },
        };
    }
}
