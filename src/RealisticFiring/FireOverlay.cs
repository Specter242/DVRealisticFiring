using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring
{
 internal sealed class FireOverlay
    {
        private const int WindowId = 0x5246_4952; // "RFIR"

        // Laid out for a 1080-line screen and scaled with its height.
        private const float Width = 540f;
        private const float Height = 462f;
        private const float Pad = 16f;
        private const float RefreshSeconds = 1f;

        public const int Pages = 3;
        private static readonly string[] PageNames = { "FIRE", "WATER", "ENGINE" };

        internal struct Gauge
        {
            public string Key, Label, Text;
            public float Value;
            public float? Band0, Band1;
            public AdviceLevel Level;
            // The smoke's color, shown under the draft dial.
            public Color? Smoke;
            // Drawn and measured with the reading, not each frame.
            public Texture2D Face;
            public float PlateWidth, TextWidth;
        }

        internal struct Row
        {
            public string Label, Value;
            public AdviceLevel? Level;
            public float? Meter;
            public float ValueWidth;
        }

        // What the card shows, read once a second.
        internal sealed class Card
        {
            public string Loco;
            public bool Oil;
            public readonly Gauge[] Gauges = new Gauge[4];
            public readonly List<Row> Rows = new List<Row>();
            public float[] ZoneCoal, ZoneGlow, ZoneClinker;
            public int Thin = -1;
            public IReadOnlyList<LightingStep> Steps;
            public Advice Advice;
        }

        private Vector2 position = new Vector2(24f, 96f);
        private Card card;
        private object readFor;
        private int readPage = -1;
        private (bool, bool) readUnits;
        private float readTime = float.NegativeInfinity;
        private RealisticFirebox shownCoal;
        private GUIStyle panel, plateOn, plateOff, loco, label, value, gaugePlate, gaugeValue, kg, ends, nextText, stepText, stepHow, fill;
        private Font fontFor;

        private static int Page => Mathf.Clamp(Main.Settings.OverlayPage, 0, Pages - 1);

        /// <summary>F6: shows the card at its first page, steps the pages, then hides it.</summary>
        public static void Step(Settings settings)
        {
            if (HudPolicy.Hidden) return;
            if (!settings.ShowOverlay)
            {
                settings.ShowOverlay = true;
                settings.OverlayPage = 0;
            }
            else if (settings.OverlayPage < Pages - 1)
                settings.OverlayPage++;
            else
                settings.ShowOverlay = false;
        }

        public void Draw(RealisticFirebox firebox, float time)
        {
            if (HudPolicy.Hidden) return;
            shownCoal = firebox;
            Styles();
            if (Stale(firebox))
                card = Measure(Read(firebox, Page));
            Show();
        }

        public void DrawOil(RealisticOilFirebox oil)
        {
            if (HudPolicy.Hidden) return;
            shownCoal = null;
            Styles();
            if (Stale(oil))
                card = Measure(Read(oil, Page));
            Show();
        }

        // The dials' faces and the texts' widths, once per reading.
        private Card Measure(Card c)
        {
            for (var i = 0; i < c.Gauges.Length; i++)
            {
                var g = c.Gauges[i];
                g.Face = OverlayArt.Dial(g.Key, g.Value, g.Band0, g.Band1, g.Level);
                g.PlateWidth = gaugePlate.CalcSize(new GUIContent(g.Label)).x;
                g.TextWidth = gaugeValue.CalcSize(new GUIContent(g.Text)).x;
                c.Gauges[i] = g;
            }
            for (var i = 0; i < c.Rows.Count; i++)
            {
                var row = c.Rows[i];
                row.ValueWidth = value.CalcSize(new GUIContent(row.Value)).x;
                c.Rows[i] = row;
            }
            return c;
        }

        private bool Stale(object source)
        {
            if (card != null && ReferenceEquals(source, readFor) && readPage == Page
                && readUnits == DisplayKey && Time.unscaledTime - readTime < RefreshSeconds)
                return false;
            readFor = source;
            readPage = Page;
            readUnits = DisplayKey;
            readTime = Time.unscaledTime;
            return true;
        }

        private void Show()
        {
            var k = OverlayStyle.Scale;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            var rect = GUI.Window(WindowId, new Rect(position, new Vector2(Width, Height)), DrawCard, GUIContent.none, GUIStyle.none);
            // Kept on the screen when dragged (Alt frees the mouse).
            position = new Vector2(Mathf.Clamp(rect.x, 0f, Mathf.Max(0f, Screen.width / k - Width)), Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, Screen.height / k - Height)));
            GUI.matrix = matrix;
        }

        // ---- Reading ----

        private static string P0(float v) => $"{Mathf.RoundToInt(v * 100f)}%";
        private static string P1(float v) => $"{v * 100f:F1}%";

        private static string FireWord(float x) => x < 0.15f ? "low" : x < 0.4f ? "light" : x < 0.65f ? "working" : x < 0.9f ? "hard" : "flat out";

        private const float DraftScale = 2.5f;
        private const float ChokedDraft = 0.9f;
        private const float ThinDraft = 1.6f;
        private const float SmotheredDraft = 0.6f;

        private static Gauge Draft(bool fireOn, float ratio, string low, string high, Color smoke)
        {
            if (!fireOn)
                return new Gauge { Key = "draft", Label = "DRAFT", Value = 0f, Band0 = ChokedDraft / DraftScale, Band1 = ThinDraft / DraftScale, Text = "no fire", Level = AdviceLevel.Ok, Smoke = smoke };
            var word = ratio < ChokedDraft ? low : ratio > ThinDraft ? high : "right";
            return new Gauge
            {
                Key = "draft", Label = "DRAFT", Value = ratio / DraftScale, Band0 = ChokedDraft / DraftScale, Band1 = ThinDraft / DraftScale,
                Text = $"{word} {Mathf.RoundToInt(Mathf.Min(ratio, 9.99f) * 100f)}%",
                Level = DraftLevel(ratio),
                Smoke = smoke,
            };
        }

        /// <summary>The draft dial's mark for a lit fire's air against its want: smothered, choked or thin, or right.</summary>
        internal static AdviceLevel DraftLevel(float ratio) =>
            ratio < SmotheredDraft ? AdviceLevel.Act : ratio < ChokedDraft || ratio > ThinDraft ? AdviceLevel.Watch : AdviceLevel.Ok;

        /// <summary>The fire dial's mark: out or low wants watching.</summary>
        internal static AdviceLevel FireLevel(bool fireOn, float heat) => !fireOn || heat < 0.15f ? AdviceLevel.Watch : AdviceLevel.Ok;

        /// <summary>The boiler dial's mark for its gauge against its working pressure.</summary>
        internal static AdviceLevel BoilerLevel(float share) => share < 0.6f || share > 1.02f ? AdviceLevel.Watch : AdviceLevel.Ok;

        // Clear smoke pale, through grey, to black.
        private static Color CoalSmoke(float density) =>
            Color.Lerp(Color.Lerp(new Color(0.81f, 0.79f, 0.75f), new Color(0.45f, 0.42f, 0.39f), Mathf.Clamp01(density / 0.4f)),
                new Color(0.07f, 0.06f, 0.06f), Mathf.Clamp01((density - 0.4f) / 0.5f));

        // The stack as an oil fireman reads it: clear, a light brown haze, grey, black.
        private static Color StackSmoke(bool fireOn, float stack, float vapor) =>
            !fireOn ? (vapor > 0.05f ? new Color(0.92f, 0.93f, 0.93f) : new Color(0.33f, 0.32f, 0.31f))
            : stack >= FiringAdvice.BlackStack ? new Color(0.16f, 0.13f, 0.11f)
            : stack >= 0.3f ? new Color(0.6f, 0.56f, 0.53f)
            : stack >= FiringAdvice.HazeStack ? new Color(0.8f, 0.72f, 0.61f)
            : new Color(0.87f, 0.91f, 0.94f);

        internal static AdviceLevel GlassLevel(float x) => x < FiringAdvice.LowGlass ? AdviceLevel.Act : x < 0.4f || x > 0.85f ? AdviceLevel.Watch : AdviceLevel.Ok;

        private static string InjectorWord(InjectorFlow flow)
        {
            switch (flow.State)
            {
                case InjectorState.Working: return $"feeding {Readout.Mass(flow.WaterIn)}/s";
                case InjectorState.Off: return "off";
                case InjectorState.Hot: return "too hot";
                case InjectorState.Priming: return "priming";
                case InjectorState.NoWater: return "no water";
                case InjectorState.LowPressure: return "waiting for pressure";
                default: return "jet broken";
            }
        }

        private static AdviceLevel InjectorLevel(InjectorState state) =>
            state == InjectorState.Hot || state == InjectorState.NoWater || state == InjectorState.Broken ? AdviceLevel.Act
            : state == InjectorState.Priming || state == InjectorState.LowPressure ? AdviceLevel.Watch : AdviceLevel.Ok;

        private static string Valves(InjectorCircuit circuit) => circuit.FixedWater
            ? $"steam {InjectorValves.Position(circuit.Control.Value)} · fixed lifting"
            : circuit.SteamValve != null
            ? $"steam {InjectorValves.Position(circuit.SteamValve.Value)} · water {P0(circuit.WaterValve.Value)}" + (circuit.TenderValveShut ? " · tender shut" : "")
            : $"lever {P0(circuit.Control.Value)}";

        private static string LocoName(TrainCar car) => car.ID;

        internal static IReadOnlyList<InjectorReading> Injectors(InjectorRig rig) => rig == null
            ? System.Array.Empty<InjectorReading>()
            : rig.Circuits.Select(c => new InjectorReading(c.Flow.State, c.Feed.Value, c.SteamValve != null, c.TenderValveShut, c.Injector.Spec.StartPressure)).ToList();

        internal static bool WaterComingIn(InjectorRig rig) =>
            rig != null && (rig.Flow.WaterIn > 0f || rig.PumpFlow.WaterIn > 0f || rig.FillRate > 0f);

        // Glass and boiler, the same on every engine: the glass as the cab's
        // shows it, and the boiler's gauge against its working pressure, its
        // good band 85 to 100 %.
        private static void WaterGauges(Card card, InjectorRig rig, BoilerWaterRig water)
        {
            var glass = GlassShown(rig, water);
            card.Gauges[2] = new Gauge { Key = "glass", Label = "GLASS", Value = glass, Band0 = 0.4f, Band1 = 0.75f, Text = P0(glass), Level = GlassLevel(glass) };
            var gauge = GaugePressure(rig, water);
            var share = gauge / WorkingPressure(rig, water);
            // Heating from cold, the water's temperature until it boils.
            var heating = water != null && water.BelowBoilingNow;
            card.Gauges[3] = new Gauge
            {
                Key = "boiler", Label = "BOILER", Value = share / 1.1f, Band0 = 0.85f / 1.1f, Band1 = 1f / 1.1f,
                Text = heating ? $"water {Readout.Temperature(water.WaterTemperature)}" : Readout.Pressure(gauge),
                Level = BoilerLevel(share),
            };
        }

        /// <summary>The water as the cab's glass shows it, 0 to 1 of the glass: the injectors' reading, else the boiler's.</summary>
        internal static float GlassShown(InjectorRig rig, BoilerWaterRig water) => rig != null ? Visuals.GaugeGlass.Read(rig)
            : water != null ? Visuals.GaugeGlass.Read(water.Car, water.WaterLevelPortId, water.GlassLevel) : 0f;

        /// <summary>The boiler's gauge pressure, bar.</summary>
        internal static float GaugePressure(InjectorRig rig, BoilerWaterRig water) =>
            (rig != null ? rig.BoilerPressure : water != null ? water.BoilerPressure : 1f) - 1f;

        /// <summary>The boiler's working pressure, where its safety valves lift, gauge bar; at least 1.</summary>
        internal static float WorkingPressure(InjectorRig rig, BoilerWaterRig water) =>
            Mathf.Max(1f, (rig != null ? rig.WorkingPressure : water != null ? water.SafetyValve : 2f) - 1f);

        internal static Card Read(RealisticFirebox firebox, int page)
        {
            var fire = firebox.Model;
            var car = firebox.Car;
            InjectorRig.TryGetTended(car, out var rig);
            // Raising steam, the game's startup speeds the fire up: said, as before.
            var c = new Card { Loco = firebox.StartupMultiplier > 1.01f ? $"{LocoName(car)} · startup ×{firebox.StartupMultiplier:F0}" : LocoName(car) };
            var heat = fire.Heat / Mathf.Max(1f, fire.Parameters.MaxHeatOutput);
            c.Gauges[0] = new Gauge
            {
                Key = "fire", Label = "FIRE", Value = heat, Band0 = 0.4f, Band1 = 0.9f, Text = fire.FireOn ? $"{FireWord(heat)} {P0(heat)}" : "out",
                Level = FireLevel(fire.FireOn, heat),
            };
            c.Gauges[1] = Draft(fire.FireOn, fire.AirRatio, "choked", "thin", CoalSmoke(fire.SmokeDensity));
            BoilerWaterRig.TryGet(car, out var waterRig);
            WaterGauges(c, rig, waterRig);
            var door = firebox.HasDoorPort ? firebox.DoorOpening : 0f;
            c.Advice = CoalAdvice(firebox, rig, waterRig);

            switch (page)
            {
                case 0:
                    var perZone = fire.Parameters.MaxCombustionRate / GrateLayout.ZoneCount;
                    c.ZoneCoal = fire.Zones.Select(z => z.Coal).ToArray();
                    c.ZoneGlow = fire.Zones.Select(z => Mathf.Clamp01(z.CombustionRate / perZone)).ToArray();
                    c.ZoneClinker = fire.Zones.Select(z => Mathf.Clamp01(z.Clinker / Mathf.Max(1e-3f, 0.5f * fire.ReferenceZoneMass))).ToArray();
                    c.Thin = FiringAdvice.ThinZone(fire.Zones);
                    c.Rows.Add(new Row { Label = "Door", Value = firebox.HasDoorPort ? P0(door) : "—" });
                    c.Rows.Add(new Row { Label = "Ashpan", Value = P0(fire.AshpanFill), Meter = fire.AshpanFill, Level = fire.AshpanFill >= FiringAdvice.FullAshpan ? AdviceLevel.Watch : AdviceLevel.Ok });
                    c.Rows.Add(new Row { Label = "Clinker", Value = Readout.Mass(fire.ClinkerMass), Level = FiringAdvice.WantsCleaning(fire) ? AdviceLevel.Watch : AdviceLevel.Ok });
                    c.Rows.Add(new Row { Label = "In the box", Value = Readout.Mass(fire.CoalMass, "F0") });
                    c.Rows.Add(CoalRow(fire.FeedMoisture, firebox.CoalCoverOpen));
                    c.Rows.Add(firebox.LastStoker is StokerFlow stoker
                        ? StokerRow(firebox, stoker)
                        : new Row { Label = "Firebox", Value = Readout.Temperature(fire.Temperature) });
                    break;
                case 1:
                    WaterRows(c, rig);
                    break;
                default:
                    EngineRows(c, car, firebox);
                    break;
            }
            return c;
        }

        // A boiler damaged past its safety valve, warned of first.
        private static Advice? Bursting(BoilerWaterRig water) =>
            water != null ? FiringAdvice.Bursting(water.BoilerPressure, water.SafetyValve, water.BurstPressure, Readout) : null;

        /// <summary>The next step at the foot of a coal fire's pages.</summary>
        // The regulator over half open: too hard at work for a shake that loses fire.
        private static bool WorkingHard(TrainCar car)
        {
            var engine = car != null ? EngineDrift.EngineOf(car) : null;
            return engine != null && engine.throttleControl.Value > 0.5f;
        }

        internal static Advice CoalAdvice(RealisticFirebox firebox, InjectorRig rig, BoilerWaterRig waterRig)
        {
            var door = firebox.HasDoorPort ? firebox.DoorOpening : 0f;
            // A cold fire wanting wood or rags none of which is at hand: where the nearest supplies are.
            var supplies = !firebox.Model.FireOn && !LighterRule.LightsCoal ? Items.SupplyPlaces.Hint(firebox.Model.StarterMass > 0f) : null;
            var glassReading = rig != null ? Visuals.GaugeGlass.Read(rig) : 1f;
            var boilerPressure = waterRig != null ? waterRig.BoilerPressure : rig != null ? rig.BoilerPressure : 1f;
            var glassCheck = waterRig != null && waterRig.HasGlassCocks
                ? waterRig.GlassChoke.Status(waterRig.ImpuritiesActive, waterRig.FoamingConcentrationNow, boilerPressure)
                : GlassCheck.Clear;
            var warmingTooFast = waterRig != null && waterRig.ThermalShockActive && waterRig.ThermalShock.WarmingTooFast;
            var superheaterHot = EngineSuperheater.TryGet(firebox.Car, out var sh) && sh.SuperheaterCareActive && sh.Model.Overheating;
            var advice = Bursting(waterRig) ?? FiringAdvice.ForCoal(firebox.Model, door, glassReading, Injectors(rig),
                waterRig != null && waterRig.DriftingWearing, LighterRule.LightsCoal, waterRig != null && waterRig.Drift.SniftingOpen,
                DriftingFittings.Valve(firebox.Car), supplies, glassCheck, boilerPressure, warmingTooFast, superheaterHot,
                firebox.StartupMultiplier > 1.01f, WorkingHard(firebox.Car),
                Main.Settings.ShakeGrateKey.keyCode != KeyCode.None ? Main.Settings.ShakeGrateKey.keyCode.ToString() : null, WaterComingIn(rig), Readout);
            if (advice.Level == AdviceLevel.Ok && firebox.StokerTableLoaded)
                advice = new Advice(AdviceLevel.Watch, "Rake the back of the fire to clear the stoker table. Ease the feed or raise the jets to keep it clear.");
            return ThenRoad(advice, firebox.Car);
        }

        /// <summary>The next step at the foot of an oil fire's pages; with its <paramref name="car"/>, the road ahead of it too.</summary>
        internal static Advice OilAdvice(OilReading reading, BoilerWaterRig waterRig, TrainCar car = null) =>
            ThenRoad(Bursting(waterRig) ?? FiringAdvice.ForOil(reading, Readout), car);

        // A lit fire and nothing to do for it: what the road ahead asks. Asked for whatever is said, so that the road
        // is followed on while the fire wants something, and known once it doesn't.
        internal static Advice ThenRoad(Advice advice, TrainCar car) =>
            FiremanRig.TryGet(car, out var fireman) ? FiringAdvice.ThenRoad(advice, fireman.RoadAdvice(Lengths)) : advice;

        internal static Card Read(RealisticOilFirebox oil, int page)
        {
            var fire = oil.Model;
            var car = oil.Car;
            InjectorRig.TryGetTended(car, out var rig);
            var c = new Card { Loco = LocoName(car), Oil = true };
            var heat = fire.Heat / Mathf.Max(1f, fire.Parameters.MaxHeatOutput);
            c.Gauges[0] = new Gauge
            {
                Key = "fire", Label = "FIRE", Value = heat, Band0 = 0.4f, Band1 = 0.9f, Text = fire.FireOn ? $"{FireWord(heat)} {P0(heat)}" : "out",
                Level = FireLevel(fire.FireOn, heat),
            };
            var stack = fire.StackSmoke;
            // The oil's air against its best mix, so 100 % is right here too.
            c.Gauges[1] = Draft(fire.FireOn, fire.ExcessAir / OilFire.BestExcessAir, "rich", "lean", StackSmoke(fire.FireOn, stack, fire.Vapor));
            BoilerWaterRig.TryGet(car, out var waterRig);
            WaterGauges(c, rig, waterRig);
            var reading = FireController.ReadOil(oil);
            c.Advice = OilAdvice(reading, waterRig, car);

            switch (page)
            {
                case 0:
                    if (FiringAdvice.Out(reading) == OilOut.Cold)
                    {
                        c.Steps = FiringAdvice.Steps(reading, Readout);
                        break;
                    }
                    var valve = oil.Feed != null ? oil.Feed.FiringValve : 0f;
                    c.Rows.Add(new Row { Label = "Firing valve", Value = $"{P0(valve)}{(oil.Stop.In ? $" · stop {P0(oil.Stop.At)}" : "")} · {Readout.Mass(fire.FeedRate, "F2")}/s" });
                    c.Rows.Add(new Row { Label = "Atomizer", Value = $"{P0(oil.AtomizerValve)} · {fire.Atomizing:F1}× need", Level = !fire.FireOn && valve <= 0.01f ? (AdviceLevel?)null : fire.Atomizing < 1f ? AdviceLevel.Act : fire.Atomizing > 2.2f ? AdviceLevel.Watch : AdviceLevel.Ok });
                    c.Rows.Add(new Row { Label = "Oil", Value = $"{Readout.Temperature(fire.OilTemperature)} · heater {P0(oil.HeaterValve)}", Level = fire.OilTemperature < OilFire.WarmOil || fire.OilTemperature > 80f ? AdviceLevel.Watch : AdviceLevel.Ok });
                    c.Rows.Add(new Row { Label = "Brick", Value = Readout.Temperature(fire.BrickTemperature) });
                    c.Rows.Add(new Row { Label = "Shop steam", Value = fire.OnSteamLine ? "on the shed's line" : oil.SteamLineOpening > 0f ? "open" : "shut" });
                    var gathered = fire.Vapor + fire.PooledOil;
                    c.Rows.Add(!fire.FireOn
                        ? new Row { Label = "Unburned oil", Value = $"{Readout.Mass(gathered)} in the box", Level = gathered > OilFire.SafeToLight ? AdviceLevel.Act : (AdviceLevel?)null }
                        : new Row { Label = "Flues", Value = $"{P0(fire.FlueSoot)} sooted", Level = fire.FlueSoot > FiringAdvice.SootedFlues ? AdviceLevel.Watch : (AdviceLevel?)null });
                    break;
                case 1:
                    WaterRows(c, rig);
                    break;
                default:
                    EngineRows(c, car, null);
                    break;
            }
            return c;
        }

        // The coal's water: rain soaks it in an open tender or bunker.
        private static Row CoalRow(float moisture, float? coverOpen)
        {
            var word = moisture >= WetCoal ? "wet" : moisture >= DampCoal ? "damp" : "dry";
            // A cover over the coal (the Hudson's bunker door) keeps the rain off while it is shut.
            var cover = coverOpen.HasValue ? (coverOpen.Value < ShutCover ? " · bunker shut" : " · bunker open") : "";
            return new Row { Label = "Coal", Value = $"{word} · {moisture:P0} water{cover}", Level = moisture >= WetCoal ? AdviceLevel.Watch : (AdviceLevel?)null };
        }

        // A cover open less than this lets in almost no rain.
        internal const float ShutCover = 0.05f;

        // Coal this wet is damp, and this wet catches slow enough to watch (share of its mass).
        internal const float DampCoal = 0.045f;
        internal const float WetCoal = 0.07f;

        private static void WaterRows(Card c, InjectorRig rig)
        {
            if (rig == null)
            {
                c.Rows.Add(new Row { Label = "Injector", Value = "the engine's own" });
                return;
            }
            if (rig.Circuits.Count == 1)
            {
                var only = rig.Circuits[0];
                c.Rows.Add(new Row { Label = "Injector", Value = InjectorWord(only.Flow), Level = InjectorLevel(only.Flow.State) });
                c.Rows.Add(new Row { Label = "Its valves", Value = Valves(only) });
            }
            else
            {
                foreach (var circuit in rig.Circuits.Take(2))
                    c.Rows.Add(new Row { Label = $"{circuit.Name} injector".Trim(), Value = $"{InjectorWord(circuit.Flow)} · {Valves(circuit)}", Level = InjectorLevel(circuit.Flow.State) });
            }
            var water = rig.Circuits.Sum(x => x.Flow.Overflow);
            var steam = rig.Circuits.Sum(x => x.Flow.OverflowSteam);
            c.Rows.Add(new Row { Label = "Overflow", Value = water > 0.05f || steam > 0.05f ? $"{Readout.Mass(water)}/s water, {Readout.MassValue(steam):F1} steam" : "dry", Level = steam > 0.05f ? AdviceLevel.Watch : (AdviceLevel?)null });
            c.Rows.Add(new Row { Label = "Feed pump", Value = rig.Pump == null ? "none fitted" : Pump(rig.PumpFlow), Level = rig.Pump != null && (rig.PumpFlow.State == FeedPumpState.Racing || rig.PumpFlow.State == FeedPumpState.LostSuction) ? AdviceLevel.Act : (AdviceLevel?)null });
            if (HandPumpRow(rig) is Row handPump)
                c.Rows.Add(handPump);
            if (BoilerWaterRig.TryGet(rig.Car, out var waterRig))
            {
                var impuritiesOn = waterRig.ImpuritiesActive;
                var look = waterRig.LookNow;
                c.Rows.Add(impuritiesOn
                    ? new Row
                    {
                        Label = "Boiler water", Value = WaterCondition.Words(look),
                        Level = look == WaterLook.Foaming ? AdviceLevel.Act : look == WaterLook.NearFoaming ? AdviceLevel.Watch : (AdviceLevel?)null,
                    }
                    : new Row { Label = "Boiler water", Value = "impurities off" });
                if (waterRig.HasGlassCocks && impuritiesOn)
                {
                    var choke = waterRig.GlassChoke;
                    c.Rows.Add(choke.IsStuck
                        ? new Row { Label = "Gauge glass", Value = "sticking · try cocks & blow through", Level = AdviceLevel.Act }
                        : choke.IsSluggish
                            ? new Row { Label = "Gauge glass", Value = "sluggish · blow through", Level = AdviceLevel.Watch }
                            : new Row { Label = "Gauge glass", Value = "lively" });
                }
                var soot = waterRig.Fouling.SootLoss;
                var surface = waterRig.HeatingSurface;
                var scale = BoilerFouling.ScaleLossOf(waterRig.Fouling.ScaleMass, surface);
                var thickness = BoilerFouling.ScaleThicknessMm(waterRig.Fouling.ScaleMass, surface);
                c.Rows.Add(new Row
                {
                    Label = "Tubes, scale", Value = $"soot {P1(soot)} · scale {P1(scale)} of the heat, {Lengths.Thickness(thickness)}",
                    Level = soot + scale >= 0.05f ? AdviceLevel.Watch : (AdviceLevel?)null,
                });
                var shock = waterRig.ThermalShock;
                if (waterRig.ThermalShockActive)
                {
                    var leakText = shock.WarmingTooFast
                        ? shock.Wear >= 0.005f ? $"WARMING TOO FAST · {P0(shock.Wear)} leak" : "WARMING TOO FAST"
                        : shock.Wear >= 0.005f
                            ? waterRig.TubeLeakRate * 60f >= 0.05f
                                ? $"{P0(shock.Wear)} leak · {Readout.Mass(waterRig.TubeLeakRate * 60f)}/min"
                                : $"{P0(shock.Wear)} tube leak"
                            : "sound";
                    var leakLevel = shock.WarmingTooFast || shock.Wear >= 0.25f ? AdviceLevel.Act
                        : shock.Wear >= 0.005f ? AdviceLevel.Watch : (AdviceLevel?)null;
                    c.Rows.Add(new Row { Label = "Tubes, stays", Value = leakText, Level = leakLevel });
                }
                else
                    c.Rows.Add(new Row { Label = "Tubes, stays", Value = "off" });
                c.Rows.Add(waterRig.Plug != null
                    ? new Row { Label = "Fusible plug", Value = waterRig.Plug.Melted ? "MELTED" : Readout.Temperature(waterRig.Plug.CoreTemperature), Level = waterRig.Plug.Melted ? AdviceLevel.Act : (AdviceLevel?)null }
                    : waterRig.Alarm != null
                        ? new Row { Label = "Low water", Value = waterRig.Alarm.Sounding ? "ALARM" : "alarm quiet", Level = waterRig.Alarm.Sounding ? AdviceLevel.Act : (AdviceLevel?)null }
                        : new Row { Label = "Low water", Value = "the engine's own" });
            }
        }

        /// <summary>
        /// While anyone works the hand pump: its rate, or what stops it (a
        /// Nexus report, audit 2026-11-21: it seemed to do nothing, its 1.5
        /// kg/s creeping up the glass); null while nobody does.
        /// </summary>
        internal static Row? HandPumpRow(InjectorRig rig)
        {
            if (rig == null || !(rig.HandPumping || rig.RemoteHandPumping))
                return null;
            var stop = rig.HandPumpStop;
            return new Row
            {
                Label = "Hand pump",
                Value = HandPump.Row(stop, rig.FillRate, InjectorRig.HandPumpMaxPressure - 1f, Readout),
                Level = stop == HandPumpStop.None ? (AdviceLevel?)null : AdviceLevel.Watch,
            };
        }

        private static string Pump(FeedPumpFlow flow)
        {
            switch (flow.State)
            {
                case FeedPumpState.Off: return "shut";
                case FeedPumpState.Feeding: return $"{Readout.Mass(flow.WaterIn)}/s at {Readout.Temperature(flow.FeedTemperature)}";
                case FeedPumpState.Choked: return $"drifting, {Readout.Mass(flow.WaterIn)}/s";
                case FeedPumpState.Racing: return "RACING: ease it";
                case FeedPumpState.LostSuction: return "LOST SUCTION";
                default: return flow.State.ToString();
            }
        }

        private static void EngineRows(Card c, TrainCar car, RealisticFirebox firebox)
        {
            if (EngineCylinders.TryGet(car, out var engine, out var cylinders))
            {
                var cycle = cylinders.Cycle;
                c.Rows.Add(new Row { Label = "Cut-off", Value = P0(cycle.Events.Cutoff) });
                c.Rows.Add(new Row { Label = "Steam chest", Value = Readout.Pressure(engine.steamChestPressureReadOut.Value - 1f) });
                c.Rows.Add(new Row { Label = "Mean pressure", Value = Readout.Pressure(cycle.MeanEffectivePressure) });
                if (EngineSuperheater.TryGet(engine, out var superheater))
                {
                    c.Rows.Add(new Row
                    {
                        Label = "Superheat",
                        Value = superheater.Model.Spec.Saturated
                            ? "none: saturated"
                            : $"{Readout.TemperatureRise(superheater.Model.Superheat)} · steam {Readout.Temperature(superheater.SteamTemperature(engine.intakePressure.Value))}",
                    });
                    if (!superheater.Model.Spec.Saturated)
                    {
                        var model = superheater.Model;
                        if (superheater.SuperheaterCareActive)
                        {
                            var status = model.Overheating ? "HOT · " : model.ApproachingOverheat ? "warm · " : "";
                            var level = model.Overheating || model.Wear >= 0.25f ? AdviceLevel.Act
                                : model.ApproachingOverheat || model.Wear >= 0.05f ? AdviceLevel.Watch : (AdviceLevel?)null;
                            c.Rows.Add(new Row
                            {
                                Label = "Elements",
                                Value = $"{Readout.Temperature(model.ElementTemperature)} · {status}{P0(model.Health)} health",
                                Level = level,
                            });
                        }
                        else
                            c.Rows.Add(new Row { Label = "Elements", Value = $"{Readout.Temperature(model.ElementTemperature)} · off" });
                    }
                }
                var condensing = cylinders.Admitted > 0f ? cylinders.Condensed / cylinders.Admitted : 0f;
                c.Rows.Add(new Row
                {
                    Label = "Steam used",
                    Value = condensing >= 0.01f ? $"{Readout.Mass(engine.exhaustFlowReadOut.Value, "F2")}/s · {P0(condensing)} condensing" : $"{Readout.Mass(engine.exhaustFlowReadOut.Value, "F2")}/s",
                });
                // The open cocks' steam to the air, and worn rings and valves blowing to the chimney (#163).
                if (cylinders.Leaks.CockRate > 0f && engine.cylinderCockControl.Value > 0f)
                    c.Rows.Add(new Row { Label = "Cylinder cocks", Value = $"open · {Readout.Mass(cylinders.Leaks.CockRate, "F2")}/s to the air" });
                var blow = EngineBlow.EffectiveOf(engine);
                if (blow >= 0.01f)
                    c.Rows.Add(new Row
                    {
                        Label = "Rings & valves",
                        Value = $"{P0(blow)} worn · blowing {Readout.Mass(cylinders.SteadyBlow, "F2")}/s",
                        Level = blow >= 0.6f ? AdviceLevel.Act : blow >= 0.25f ? AdviceLevel.Watch : (AdviceLevel?)null,
                    });
            }
            else
                c.Rows.Add(new Row { Label = "Cylinders", Value = "the engine's own" });
            c.Rows.Add(firebox != null && firebox.LastStoker is StokerFlow stoker
                ? StokerRow(firebox, stoker)
                : new Row { Label = "Stoker", Value = "none fitted" });
            c.Rows.Add(RealisticBooster.TryGet(car, out var booster) && booster.Fitted
                ? BoosterRow(booster)
                : new Row { Label = "Booster", Value = "none fitted" });
        }

        /// <summary>
        /// The booster's latch and what it is doing: cut out, idling, its
        /// cocks open, or working, with its pull in gear (audit 2026-11-21:
        /// an idling booster, its latch down, read "up").
        /// </summary>
        internal static Row BoosterRow(RealisticBooster booster)
        {
            var flow = booster.Flow;
            if (booster.IdleReason is string idle)
                return new Row { Label = "Booster", Value = idle };
            return new Row
            {
                Label = "Booster",
                Value = BoosterReadout.Row(flow, booster.Latched, booster.Model.Warmth),
                Level = BoosterReadout.Urgent(flow) ? AdviceLevel.Act : BoosterReadout.Watch(flow) ? AdviceLevel.Watch : (AdviceLevel?)null,
            };
        }

        private static Row StokerRow(RealisticFirebox firebox, StokerFlow flow)
        {
            var table = firebox.StokerTableCoal;
            var status = flow.Jammed ? "JAMMED" : P0(firebox.StokerEngineSpeed);
            return new Row { Label = "Stoker",
                Value = table > .1f ? $"{status} · table {Readout.Mass(table)}" : $"{status} · jets {Readout.Pressure(flow.ManifoldPressure)}",
                Level = flow.Jammed ? AdviceLevel.Act : firebox.StokerTableLoaded
                    ? AdviceLevel.Watch : (AdviceLevel?)null };
        }

        // ---- Drawing ----

        private void Styles()
        {
            var font = PlumeAssets.OverlayFont;
            if (panel != null && fontFor == font)
                return;
            fontFor = font;
            // Measured with another font: read again.
            readTime = float.NegativeInfinity;
            var plateFont = OverlayStyle.PlateFont;
            GUIStyle Text(int size, Color color, TextAnchor anchor, Font f = null) => OverlayStyle.Text(size, color, anchor, f);
            panel = OverlayStyle.Back(OverlayArt.Panel, 10);
            fill = OverlayStyle.Back(OverlayArt.Rounded, 5);
            plateOff = OverlayStyle.PlateOff(15);
            plateOn = OverlayStyle.PlateOn(plateOff);
            loco = Text(16, OverlayArt.Soft, TextAnchor.MiddleRight);
            label = Text(16, OverlayArt.Soft, TextAnchor.MiddleLeft);
            value = Text(19, OverlayArt.Cream, TextAnchor.MiddleRight);
            gaugePlate = new GUIStyle(Text(14, OverlayArt.Cream, TextAnchor.MiddleCenter, plateFont)) { normal = { background = OverlayArt.PlateOff, textColor = OverlayArt.Cream }, border = new RectOffset(5, 5, 5, 5), padding = new RectOffset(8, 8, 2, 1) };
            gaugeValue = Text(18, OverlayArt.Cream, TextAnchor.MiddleLeft);
            kg = Text(17, OverlayArt.Cream, TextAnchor.MiddleCenter, plateFont);
            ends = Text(13, OverlayArt.Soft, TextAnchor.MiddleCenter, plateFont);
            nextText = new GUIStyle(Text(19, OverlayArt.Cream, TextAnchor.UpperLeft)) { wordWrap = true };
            nextFit = new GUIStyle(nextText);
            nextFitFor = null;
            stepText = Text(17, OverlayArt.Soft, TextAnchor.MiddleLeft);
            stepHow = Text(14, OverlayArt.Dim, TextAnchor.MiddleLeft);
        }

        private void DrawCard(int id)
        {
            var c = card;
            if (c == null)
                return;
            GUI.Box(new Rect(0f, 0f, Width, Height), GUIContent.none, panel);
            OverlayStyle.Rivets(Width);

            // The page plates; Alt+click one to turn to it.
            for (var i = 0; i < Pages; i++)
            {
                var name = i == 0 && c.Oil ? "BURNER" : PageNames[i];
                if (GUI.Button(new Rect(Pad + i * 102f, 12f, 96f, 26f), name, i == Page ? plateOn : plateOff) && i != Page)
                    Main.Settings.OverlayPage = i;
            }
            GUI.Label(new Rect(Width - Pad - 200f, 12f, 200f, 26f), c.Loco, loco);

            var cell = (Width - 2f * Pad - 18f) / 4f;
            for (var i = 0; i < 4; i++)
                DrawGauge(c.Gauges[i], Pad + i * (cell + 6f), 46f, cell);

            var body = new Rect(Pad, 180f, Width - 2f * Pad, 196f);
            if (c.Steps != null)
                DrawSteps(c.Steps, body);
            else if (c.ZoneCoal != null)
            {
                DrawGrate(c, body.x, body.y);
                DrawRows(c.Rows, new Rect(body.x + 222f, body.y, body.width - 222f, body.height), 30f);
            }
            else
                DrawRows(c.Rows, body, Mathf.Min(32f, body.height / Mathf.Max(1, c.Rows.Count)));

            DrawNext(c.Advice, new Rect(Pad, 388f, Width - 2f * Pad, 64f));

            // Dragged by its head, outside the plates.
            GUI.DragWindow(new Rect(Pad + 3f * 102f, 0f, Width - Pad - 3f * 102f, 42f));
        }

        private void DrawGauge(Gauge g, float x, float y, float width)
        {
            const float dialWidth = 112f;
            var dialHeight = dialWidth * OverlayArt.DialHeight / OverlayArt.DialWidth;
            if (g.Face != null)
                GUI.DrawTexture(new Rect(x + (width - dialWidth) / 2f, y, dialWidth, dialHeight), g.Face);
            GUI.Box(new Rect(x + (width - g.PlateWidth) / 2f, y + 78f, g.PlateWidth, 20f), g.Label, gaugePlate);
            var textWidth = g.TextWidth;
            var total = 12f + 6f + textWidth;
            var start = x + (width - total) / 2f;
            Mark(g.Level, new Rect(start, y + 107f, 11f, 11f));
            GUI.Label(new Rect(start + 18f, y + 101f, textWidth + 2f, 24f), g.Text, gaugeValue);
            if (g.Smoke.HasValue)
            {
                // The smoke's color, edged so black still shows on the iron.
                var pill = new Rect(x + (width - 72f) / 2f, y + 127f, 72f, 7f);
                Fill(Grow(pill, 1f), new Color(1f, 1f, 1f, 0.3f));
                Fill(pill, g.Smoke.Value);
            }
        }

        private static void Mark(AdviceLevel level, Rect rect) => OverlayStyle.Mark(level, rect);

        private void Fill(Rect rect, Color color)
        {
            var old = GUI.backgroundColor;
            GUI.backgroundColor = color;
            GUI.Box(rect, GUIContent.none, fill);
            GUI.backgroundColor = old;
        }

        private static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + 2f * by, r.height + 2f * by);

        // The grate as seen from the cab: the front at the top, the door at the bottom.
        private void DrawGrate(Card c, float x, float y)
        {
            const float w = 62f, h = 40f, gap = 4f;
            var width = 3f * w + 2f * gap;
            GUI.Label(new Rect(x, y, width, 16f), "FRONT", ends);
            var aim = shownCoal != null ? shownCoal.HoverAim : null;
            var aimed = aim.HasValue && aim.Value.IsLiveAt(Time.time) ? (int)aim.Value.Zone : -1;
            for (var r = GrateLayout.Rows - 1; r >= 0; r--)
            {
                for (var col = 0; col < GrateLayout.Columns; col++)
                {
                    var i = (int)GrateLayout.At(r, col);
                    var rect = new Rect(x + col * (w + gap), y + 18f + (GrateLayout.Rows - 1 - r) * (h + gap), w, h);
                    if (i == aimed)
                        Fill(Grow(rect, 3f), OverlayArt.Steam);
                    else if (i == c.Thin)
                    {
                        Fill(Grow(rect, 4f), OverlayArt.Caution);
                        Fill(Grow(rect, 2f), OverlayArt.Ink);
                    }
                    var glow = c.ZoneGlow[i];
                    Fill(rect, OverlayArt.Ember(glow));
                    if (c.ZoneClinker[i] > 0.1f)
                    {
                        var old = GUI.color;
                        GUI.color = new Color(0.6f, 0.63f, 0.65f);
                        GUI.DrawTexture(new Rect(rect.x + 4f, rect.yMax - 7f, (w - 8f) * Mathf.Clamp(c.ZoneClinker[i], 0.15f, 1f), 4f), OverlayArt.White);
                        GUI.color = old;
                    }
                    kg.normal.textColor = glow > 0.72f ? OverlayArt.Ink : OverlayArt.Cream;
                    GUI.Label(rect, Readout.MassValue(c.ZoneCoal[i]).ToString("F1"), kg);
                    if (i == c.Thin && i != aimed)
                    {
                        var old = GUI.color;
                        GUI.color = OverlayArt.Ink;
                        GUI.DrawTexture(new Rect(rect.xMax - 13f, rect.y + 3f, 10f, 10f), OverlayArt.Mark(AdviceLevel.Watch));
                        GUI.color = old;
                    }
                }
            }
            GUI.Label(new Rect(x, y + 18f + 3f * (h + gap), width, 16f), "DOOR", ends);
        }

        private void DrawRows(List<Row> rows, Rect area, float height)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var r = new Rect(area.x, area.y + i * height, area.width, height);
                GUI.Label(new Rect(r.x, r.y, r.width * 0.45f, r.height), row.Label, label);
                var size = row.ValueWidth;
                var valueWidth = Mathf.Min(size, r.width - 8f);
                GUI.Label(new Rect(r.xMax - valueWidth, r.y, valueWidth, r.height), row.Value, value);
                var left = r.xMax - valueWidth - 6f;
                if (row.Level.HasValue)
                {
                    Mark(row.Level.Value, new Rect(left - 11f, r.y + (r.height - 11f) / 2f, 11f, 11f));
                    left -= 17f;
                }
                if (row.Meter.HasValue)
                {
                    var bar = new Rect(left - 64f, r.y + (r.height - 8f) / 2f, 64f, 8f);
                    var old = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, 0.1f);
                    GUI.DrawTexture(bar, OverlayArt.White);
                    GUI.color = OverlayArt.Soft;
                    GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(row.Meter.Value), bar.height), OverlayArt.White);
                    GUI.color = OverlayArt.Caution;
                    GUI.DrawTexture(new Rect(bar.x + bar.width / 2f - 1f, bar.y - 2f, 2f, bar.height + 4f), OverlayArt.White);
                    GUI.color = old;
                }
                OverlayStyle.Rule(r);
            }
        }

        // Lighting a cold oil fire: done steps ticked, the current one lit.
        private void DrawSteps(IReadOnlyList<LightingStep> steps, Rect area)
        {
            var y = area.y + 2f;
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                var dot = new Rect(area.x, y + 2f, 22f, 22f);
                Fill(dot, step.Current ? OverlayArt.Caution : step.Done ? new Color(1f, 1f, 1f, 0.12f) : new Color(1f, 1f, 1f, 0.05f));
                ends.normal.textColor = step.Current ? OverlayArt.Ink : step.Done ? OverlayArt.Cream : OverlayArt.Soft;
                if (step.Done)
                {
                    var old = GUI.color;
                    GUI.color = OverlayArt.Cream;
                    GUI.DrawTexture(Grow(dot, -5f), OverlayArt.Check);
                    GUI.color = old;
                }
                else
                    GUI.Label(dot, (i + 1).ToString(), ends);
                ends.normal.textColor = OverlayArt.Soft;
                stepText.normal.textColor = step.Current ? OverlayArt.Cream : step.Done ? OverlayArt.Dim : OverlayArt.Soft;
                GUI.Label(new Rect(area.x + 32f, y, area.width - 32f, 26f), step.Title, stepText);
                y += 27f;
                if (step.Current)
                {
                    GUI.Label(new Rect(area.x + 32f, y - 4f, area.width - 32f, 20f), step.How, stepHow);
                    y += 18f;
                }
            }
        }

        private const int SmallestNext = 14;
        private GUIStyle nextFit;
        private string nextFitFor;

        private GUIStyle FitNext(string text, Rect area)
        {
            if (text == nextFitFor)
                return nextFit;
            nextFitFor = text;
            var content = new GUIContent(text);
            for (var size = nextText.fontSize; size >= SmallestNext; size--)
            {
                nextFit.fontSize = size;
                if (nextFit.CalcHeight(content, area.width) <= area.height)
                    break;
            }
            return nextFit;
        }

        private void DrawNext(Advice advice, Rect rect)
        {
            OverlayStyle.LevelBox(rect, advice.Level, fill);
            var area = new Rect(rect.x + 30f, rect.y + 6f, rect.width - 40f, rect.height - 10f);
            GUI.Label(area, advice.Text, FitNext(advice.Text, area));
        }
    }
}
