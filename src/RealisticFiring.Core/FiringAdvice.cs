using System;
using System.Collections.Generic;
using System.Linq;

namespace RealisticFiring.Core
{
    /// <summary>How pressing a reading or a next step is: shown with a mark and a color.</summary>
    public enum AdviceLevel
    {
        /// <summary>In hand; nothing to do but keep at it.</summary>
        Ok,

        /// <summary>Wants doing soon.</summary>
        Watch,

        /// <summary>Wants doing now.</summary>
        Act,
    }

    /// <summary>The one next step, in a fireman's words.</summary>
    public readonly struct Advice
    {
        public Advice(AdviceLevel level, string text, int lightingStep = 0)
        {
            Level = level;
            Text = text;
            LightingStep = lightingStep;
        }

        public AdviceLevel Level { get; }
        public string Text { get; }

        /// <summary>
        /// The step of firing up an oil engine it gives: 1 to
        /// <see cref="FiringAdvice.LightingSteps"/> while lighting, one more
        /// once the shed's steam can come off, otherwise 0.
        /// </summary>
        public int LightingStep { get; }
    }

    /// <summary>One injector, as the next step reads it.</summary>
    public readonly struct InjectorReading
    {
        public InjectorReading(InjectorState state, float waterValve, bool steamValve, bool tenderValveShut = false,
            float startPressure = InjectorSpec.DefaultStartPressure)
        {
            State = state;
            WaterValve = waterValve;
            SteamValve = steamValve;
            TenderValveShut = tenderValveShut;
            StartPressure = startPressure;
        }

        public InjectorState State { get; }

        /// <summary>Absolute bar needed for this injector to pick up.</summary>
        public float StartPressure { get; }

        /// <summary>The water valve (or the one lever), 0 to 1.</summary>
        public float WaterValve { get; }

        /// <summary>Whether it has its own steam valve (Off, Prime, Feed).</summary>
        public bool SteamValve { get; }

        /// <summary>Whether the tender's water valve to it is shut.</summary>
        public bool TenderValveShut { get; }
    }

    /// <summary>An oil fire and its engine, as the next step reads them.</summary>
    public struct OilReading
    {
        public bool FireOn;
        public float Vapor;
        public float PooledOil;
        public bool OnSteamLine;
        public float SteamLineOpening;
        /// <summary>Boiler pressure, absolute bar.</summary>
        public float BoilerPressure;
        public float OilTemperature;
        public float Torch;
        public float BrickTemperature;
        public float StackSmoke;
        public float FlueSoot;
        public bool BlowerOn;
        public bool AtomizerOpen;
        /// <summary>The firing valve, 0 to 1, as its stop lets it.</summary>
        public float FiringValve;
        /// <summary>Oil running to the burner, firebox kg/s.</summary>
        public float FeedRate;
        /// <summary>The atomizer's steam over what the oil needs.</summary>
        public float Atomizing;
        public float DoorOpening;
        public bool FiremanActive;
        /// <summary>Whether a shed stand's blower line reaches the engine: the shed's steam comes only by plugging one in.</summary>
        public bool StandNearby;
        public float GlassLevel;
        public GlassCheck GlassCheck;
        public IReadOnlyList<InjectorReading> Injectors;
        public bool WaterComingIn;
        /// <summary>Whether the cold boiler is warming too fast and needs the fire eased.</summary>
        public bool BoilerWarmingTooFast;
        /// <summary>Whether the superheater elements are overheating with the throttle shut.</summary>
        public bool SuperheaterHot;
        /// <summary>Whether the locomotive has a cab drifting valve fitted.</summary>
        public bool DriftingValve;
    }

    /// <summary>Where an oil fire that is out stands (<see cref="FiringAdvice.Out"/>).</summary>
    public enum OilOut
    {
        /// <summary>It burns.</summary>
        Lit,
        /// <summary>A cold engine: the lighting steps.</summary>
        Cold,
        /// <summary>Oil runs in with too little steam to burn it.</summary>
        Unburned,
        /// <summary>Vapor or pooled oil would flare back on relighting.</summary>
        NotClear,
        /// <summary>No steam for the burner, the boiler's or the shed's.</summary>
        NoSteam,
        /// <summary>The oil is too cold to run.</summary>
        ColdOil,
        /// <summary>The oil shut off, the brick hot enough to relight it.</summary>
        ShutOff,
        /// <summary>The firing valve is open and no oil comes.</summary>
        NoOil,
        /// <summary>Oil and steam both on, on hot brick, and blown out.</summary>
        BlownOut,
        /// <summary>The brick too cool to relight it: the torch.</summary>
        Torch,
    }

    /// <summary>One step of lighting an oil fire, for the overlay's checklist.</summary>
    public readonly struct LightingStep
    {
        public LightingStep(string title, string how, bool done, bool current)
        {
            Title = title;
            How = how;
            Done = done;
            Current = current;
        }

        public string Title { get; }
        public string How { get; }
        public bool Done { get; }
        public bool Current { get; }
    }

 public static class FiringAdvice
    {
        /// <summary>The glass this low wants the injector on, 0 to 1.</summary>
        public const float LowGlass = 0.3f;

        /// <summary>Smoke this thick with the door shut wants the door cracked.</summary>
        public const float Smoking = 0.4f;

        /// <summary>The door open this far already burns the smoke off.</summary>
        public const float CrackedDoor = 0.2f;

        /// <summary>A zone with less than this share of the middle zone's coal is burning thin.</summary>
        public const float ThinShare = 0.35f;

        /// <summary>The share of the bed that is ash, coal and ash on the grate together; 0 with nothing on it.</summary>
        public static float AshShare(FireModel fire)
        {
            var bed = fire.CoalMass + fire.AshMass;
            return bed > 0f ? fire.AshMass / bed : 0f;
        }

        /// <summary>Whether ash wants shaking through the grate: over <see cref="AutoFireman.ShakeAshShare"/> of the bed, as the fireman shakes.</summary>
        public static bool WantsShake(FireModel fire) => fire.FireOn && AshShare(fire) > AutoFireman.ShakeAshShare;

        /// <summary>
        /// A shake to tell the player of: <see cref="WantsShake"/>, but not while a fire is starting
        /// (<paramref name="boostedStart"/>, or the wood still in), where the bed is young and a shake loses fire. The
        /// advice and the Cleaning checklist both read it, so they agree (game, job 3126: the checklist asked for a
        /// shake through most of every boosted start while the advice held it back).
        /// </summary>
        public static bool ShakeDue(FireModel fire, bool boostedStart) => !boostedStart && fire.StarterMass <= 0f && WantsShake(fire);

        // The shake, in a fireman's words: a half stroke of the fire-dump lever (or the Shake grate key) with the
        // engine eased; working hard, a short rock (a wiggle, almost no fire lost) until it can be eased.
        private static string ShakeText(bool workingHard, string shakeKey)
        {
            var key = string.IsNullOrEmpty(shakeKey) ? "" : $", or {shakeKey}";
            return workingHard
                ? "Ash is building on the grate: a short rock of the fire-dump lever now, and a proper shake when you ease the throttle."
                : $"Ash is building on the grate: give it a shake with the throttle eased (half a stroke of the fire-dump lever{key}).";
        }

        /// <summary>Whether the coal itself has caught, this much of it burning, kg: the wood has done its work.</summary>
        public static bool Caught(FireModel fire) => fire.FireOn && fire.BurningMass >= CaughtCoal;

        private const float CaughtCoal = 0.5f;

        /// <summary>Raising steam standing, a bed over this many times the automatic fireman's thin cold bed is too thick for natural draft.</summary>
        public const float ThickColdBed = 2f;

        /// <summary>The ashpan this full wants emptying, as the fireman says.</summary>
        public const float FullAshpan = 0.5f;

        /// <summary>Absolute bar below which a dead engine has no steam for the burner.</summary>
        public const float DeadBoiler = 2f;

        /// <summary>Absolute bar from which the boiler's own steam can take over from the shed's.</summary>
        public const float OwnSteam = 7.9f;

        /// <summary>Oil this warm runs: a little below where it runs freely.</summary>
        public const float RunningOil = OilFire.WarmOil - 5f;

        /// <summary>Stack smoke from this is black, below the light haze is clear.</summary>
        public const float BlackStack = 0.6f;
        public const float HazeStack = 0.08f;

        /// <summary>Flues this sooted want sanding.</summary>
        public const float SootedFlues = 0.3f;

        public const int LightingSteps = 5;

        /// <summary>
        /// The next step on a coal fire; <paramref name="driftingHookedUp"/>, the
        /// engine drifts with its throttle shut and reverser hooked up;
        /// <paramref name="lighterLightsCoal"/>, the lighter lights laid coal
        /// as in the stock game (<see cref="LighterLighting"/>);
        /// <paramref name="sniftingOpen"/>, its snifting valves stand open,
        /// sparing it most of the drifting wear (<see cref="Drifting.SniftingShare"/>);
        /// <paramref name="driftingValve"/>, it has a drifting valve in the cab.
        /// </summary>
        public static Advice ForCoal(FireModel fire, float door, float glass, IReadOnlyList<InjectorReading> injectors, bool driftingHookedUp = false,
            bool lighterLightsCoal = false, bool sniftingOpen = false, bool driftingValve = false, SupplyHint? supplies = null,
            GlassCheck glassCheck = GlassCheck.Clear, float boilerPressure = GaugeGlassChoke.BlowMinPressure,
            bool boilerWarmingTooFast = false, bool superheaterHot = false, bool boostedStart = false,
            bool workingHard = false, string shakeKey = null, bool waterComingIn = false, DisplayUnits units = default)
        {
            if (fire == null)
                throw new ArgumentNullException(nameof(fire));
            var canBlowGlass = GaugeGlassChoke.CanBlowThrough(boilerPressure);
            if (glassCheck == GlassCheck.Stuck && canBlowGlass)
                return new Advice(AdviceLevel.Act, "The glass looks dead — don't trust it: check the try cocks and blow the glass through.");
            if (WaterAdvice(glass, boilerPressure, injectors, waterComingIn, !fire.FireOn) is Advice water)
                return water;
            if (!fire.FireOn && lighterLightsCoal)
                return new Advice(AdviceLevel.Watch, fire.CoalMass > 0f
                    ? "Coal is laid: light it with the lighter at the open fire door."
                    : fire.StarterMass > 0f
                        ? "Wood is laid: lay some coal over it and light it with the lighter at the open door, or light the wood with a burning oiled rag."
                        : "The fire's out: shovel in some coal and light it with the lighter at the open fire door.");
            // With none at hand, where the nearest supplies are (supplies, the F6 supply hint).
            if (!fire.FireOn && supplies is SupplyHint hint)
                return new Advice(AdviceLevel.Watch, fire.StarterMass > 0f
                    ? $"Wood is laid: the nearest {hint.Wanted} are by {hint.Where}. Oil a rag, light it with the lighter, and throw it onto the wood."
                    : $"The fire's out: the nearest {hint.Wanted} are by {hint.Where}. Lay four or more pieces together through the open door, then a burning oiled rag.");
            if (!fire.FireOn)
                return new Advice(AdviceLevel.Watch, fire.StarterMass > 0f
                    ? "Wood is laid: oil a rag, light it with the lighter, and throw it onto the wood. Four or more pieces together keep each other burning."
                    : "The fire's out: take wood and a rag from the supplies at an engine shed or loco track, and lay four or more pieces together through the open door.");
            if (fire.StarterAlight && !Caught(fire))
            {
                // Established: flames over most of a zone's wood, keeping
                // themselves going without the rag.
                var established = false;
                var flaming = false;
                for (var z = 0; z < GrateLayout.ZoneCount; z++)
                {
                    var s = fire.Starters[z];
                    flaming |= s.Involved > 0f;
                    established |= fire.WoodIgnitionSupport((GrateZone)z) > 0.3f
                                   || s.Flaming > 0.8f && s.MassFlux >= StarterFuel.CriticalMassFlux && !s.RagLit;
                }
                if (established)
                    return new Advice(AdviceLevel.Watch, "The wood is burning well: add a little coal over it and let that catch.");
                if (flaming)
                    return new Advice(AdviceLevel.Watch, "The wood has caught: let the flames take all of it before adding coal. Keep air reaching the fire.");
                return RagAdvice(fire);
            }
            if (boilerWarmingTooFast)
                return new Advice(AdviceLevel.Act, "Ease the fire — boiler warming too fast.");
            if (superheaterHot)
                return new Advice(AdviceLevel.Act, driftingValve
                    ? "Superheater hot — crack throttle or drifting valve."
                    : "Superheater hot — crack throttle or close the damper.");
            // Raising steam standing under the accelerated startup (boostedStart): natural draft burns no more than a
            // thin fire until the blower has steam (the automatic fireman keeps to AutoFireman.ColdDraftFire there; a
            // thick bed only smokes and wastes coal).
            if (boostedStart && boilerPressure < AutoFireman.ColdDraftPressure
                && fire.CoalMass > ThickColdBed * AutoFireman.ColdDraftFire * fire.Parameters.MaxCoalCapacity)
                return new Advice(AdviceLevel.Watch, "Keep a thin, bright fire until the blower has steam: the natural draft can't burn more.");
            if (glassCheck == GlassCheck.Sluggish && canBlowGlass)
                return new Advice(AdviceLevel.Watch, "The glass is moving sluggishly: blow it through with its bottom cock and check the try cocks.");
            if (driftingHookedUp)
            {
                var spare = driftingValve ? "open the drifting valve, drop the reverser to full gear, or crack the throttle" : "drop the reverser to full gear, or crack the throttle";
                return new Advice(AdviceLevel.Watch, sniftingOpen
                    ? $"Drifting hooked up: the snifting valves spare most of it; {spare} to spare the rest."
                    : $"Drifting hooked up with the throttle shut: {spare}.");
            }
            if (fire.SmokeDensity >= Smoking && door < CrackedDoor)
                return new Advice(AdviceLevel.Watch, "She's smoking: crack the fire door to burn it off.");
            var thin = ThinZone(fire.Zones);
            if (thin >= 0)
                return new Advice(AdviceLevel.Watch, $"Fire the {GrateLayout.Describe((GrateZone)thin)}: it's burning thin ({units.Mass(fire.Zones[thin].Coal)}).");
            var clean = WantsCleaning(fire);
            var pan = fire.AshpanFill >= FullAshpan;
            var shake = ShakeDue(fire, boostedStart);
            if (clean && pan)
                return new Advice(AdviceLevel.Watch, "Clinker's building and the ashpan's half full: clean the fire and empty the pan.");
            if (clean)
                return new Advice(AdviceLevel.Watch, "Clinker's building: clean the fire.");
            if (pan && shake)
                return new Advice(AdviceLevel.Watch, "Ash is building on the grate and the ashpan's half full: empty the pan on a service or shed track, then shake the grate.");
            if (pan)
                return new Advice(AdviceLevel.Watch, "Ashpan's half full: empty it on a service or shed track.");
            if (shake)
                return new Advice(AdviceLevel.Watch, ShakeText(workingHard, shakeKey));
            if (glassCheck == GlassCheck.Due && canBlowGlass)
                return new Advice(AdviceLevel.Watch, "Dirty water and the glass hasn't been blown through lately: crack its bottom cock to see it's free.");
            return new Advice(AdviceLevel.Ok, "Steady fire. Keep firing light and often.");
        }

        /// <summary>The road ahead (<see cref="RoadAdvisor"/>) comes after everything else: said only where there is nothing to do.</summary>
        public static Advice ThenRoad(Advice advice, Advice? road) => advice.Level == AdviceLevel.Ok && road.HasValue ? road.Value : advice;

        private static Advice RagAdvice(FireModel fire)
        {
            var wood = false;
            var smothered = false;
            for (var z = 0; z < GrateLayout.ZoneCount; z++)
            {
                if (fire.Starters[z].Wood < StarterFuel.PieceMass * 0.5f)
                    continue;
                wood = true;
                smothered |= fire.Starters[z].RagLit && fire.CoalOnWood((GrateZone)z) >= StarterFuel.CoverHalf;
            }
            if (!wood)
                return new Advice(AdviceLevel.Act, "The rag has no wood to light: lay four or more pieces of wood while it burns.");
            if (smothered)
                return new Advice(AdviceLevel.Act, "Coal fired on top of the young wood smothers it: dump the fire and lay the wood again, with coal only once it burns well.");
            return new Advice(AdviceLevel.Watch, "The rag is heating the wood: give it a minute. Coal on top now would smother it.");
        }

        public static Advice? Bursting(float pressure, float safetyValve, float burst, DisplayUnits units = default)
        {
            if (!(burst < safetyValve))
                return null;
            return new Advice(pressure > burst - AutoFiremanBase.BurstMargin ? AdviceLevel.Act : AdviceLevel.Watch,
                $"The boiler's damaged: it would burst at {units.Pressure(burst - 1f)}, under the safety valve. Keep the pressure down and get it repaired.");
        }

        /// <summary>The zone burning thinnest against the middle of the bed, or -1 when none is thin.</summary>
        public static int ThinZone(IReadOnlyList<ZoneState> zones)
        {
            if (zones == null || zones.Count == 0)
                return -1;
            var sorted = zones.Select(z => z.Coal).OrderBy(c => c).ToList();
            var middle = sorted[sorted.Count / 2];
            var thinnest = 0;
            for (var i = 1; i < zones.Count; i++)
                if (zones[i].Coal < zones[thinnest].Coal)
                    thinnest = i;
            return zones[thinnest].Coal < ThinShare * middle ? thinnest : -1;
        }

        /// <summary>Whether any zone holds enough clinker that the fireman would clean the fire.</summary>
        public static bool WantsCleaning(FireModel fire) =>
            fire.Zones.Any(z => z.Clinker > AutoFireman.CleanClinkerShare * fire.ReferenceZoneMass);

        /// <summary>The next step on an oil fire: lighting it up, then reading the burner.</summary>
        public static Advice ForOil(OilReading oil, DisplayUnits units = default)
        {
            var canBlowGlass = GaugeGlassChoke.CanBlowThrough(oil.BoilerPressure);
            // Water before fire: a fire lit over an empty glass burns the
            // crown sheet (audit 2026-11-09: the lighting steps came first).
            if (oil.GlassCheck == GlassCheck.Stuck && canBlowGlass)
                return new Advice(AdviceLevel.Act, "The glass looks dead — don't trust it: check the try cocks and blow the glass through.");
            if ((oil.FireOn || oil.GlassLevel < LowGlass)
                && WaterAdvice(oil.GlassLevel, oil.BoilerPressure, oil.Injectors, oil.WaterComingIn, !oil.FireOn) is Advice water)
                return water;
            if (!oil.FireOn)
                return IsCold(oil) ? Lighting(oil, units) : Relighting(oil, units);
            if (oil.FeedRate > 0f && oil.Atomizing < OilFire.FlameAtomizing)
                return new Advice(AdviceLevel.Act, (oil.AtomizerOpen ? "Too little atomizer steam" : "Atomizer shut")
                    + ": the oil's burning raw off the pan and brick, black and weak. Open the atomizer or shut the firing valve before she goes out.");
            if (oil.OilTemperature > OilFire.HotOil)
                return new Advice(AdviceLevel.Act, $"The oil's too hot ({units.Temperature(oil.OilTemperature)}): it sputters and smokes. Shut the OIL HEATER and let it cool.");
            if (oil.BoilerWarmingTooFast)
                return new Advice(AdviceLevel.Act, "Ease the fire — boiler warming too fast.");
            if (oil.SuperheaterHot)
                return new Advice(AdviceLevel.Act, oil.DriftingValve
                    ? "Superheater hot — crack throttle or drifting valve."
                    : "Superheater hot — crack throttle or ease the firing valve.");
            if (oil.OnSteamLine && oil.SteamLineOpening > 0f && oil.BoilerPressure >= OwnSteam)
                return new Advice(AdviceLevel.Watch, $"She makes her own steam ({units.Pressure(oil.BoilerPressure - 1f)}): shut the stand's valve and take its line off before you leave.", LightingSteps + 1);
            if (oil.GlassCheck == GlassCheck.Sluggish && canBlowGlass)
                return new Advice(AdviceLevel.Watch, "The glass is moving sluggishly: blow it through with its bottom cock and check the try cocks.");
            if (oil.StackSmoke >= BlackStack)
                return new Advice(AdviceLevel.Act, "Black at the stack: too much oil for the air. Ease the firing valve or open the damper.");
            if (oil.StackSmoke < HazeStack)
                return new Advice(AdviceLevel.Watch, "Clear stack: too much air, wasting heat. Ease the damper or blower, or give her more oil.");
            if (oil.FlueSoot > SootedFlues)
                return new Advice(AdviceLevel.Watch, "Flues are sooting: at speed, fill the sand scoop at the sand box and throw it in through the peep hole.");
            if (oil.GlassCheck == GlassCheck.Due && canBlowGlass)
                return new Advice(AdviceLevel.Watch, "Dirty water and the glass hasn't been blown through lately: crack its bottom cock to see it's free.");
            return new Advice(AdviceLevel.Ok, "Light haze at the stack: she's burning right.");
        }

 public static bool IsCold(OilReading oil) => oil.BrickTemperature <= OilFire.BrickRelights && oil.BoilerPressure < OwnSteam;

        /// <summary>Where an oil fire that is out stands, most pressing first: unburned oil before relighting.</summary>
        public static OilOut Out(OilReading oil)
        {
            if (oil.FireOn)
                return OilOut.Lit;
            if (IsCold(oil))
                return OilOut.Cold;
            var valveOpen = oil.FiringValve > 0.01f;
            if (valveOpen && oil.FeedRate > 0f && (!oil.AtomizerOpen || oil.Atomizing < OilFire.FlameAtomizing))
                return OilOut.Unburned;
            if (oil.Vapor + oil.PooledOil > OilFire.SafeToLight)
                return OilOut.NotClear;
            if (!HasSteam(oil))
                return OilOut.NoSteam;
            var hot = oil.BrickTemperature > OilFire.BrickRelights;
            if (oil.OilTemperature < (hot ? OilFire.OilStops : RunningOil))
                return OilOut.ColdOil;
            if (!hot)
                return OilOut.Torch;
            return !valveOpen ? OilOut.ShutOff : oil.FeedRate <= 0f ? OilOut.NoOil : OilOut.BlownOut;
        }

        private static bool HasSteam(OilReading oil) => oil.OnSteamLine || oil.BoilerPressure >= DeadBoiler;

        // A fire out on an engine that is not cold: what happened, and what to do.
        private static Advice Relighting(OilReading oil, DisplayUnits units)
        {
            var state = Out(oil);
            var hot = oil.BrickTemperature > OilFire.BrickRelights;
            var valveOpen = oil.FiringValve > 0.01f;
            var gathered = oil.Vapor + oil.PooledOil;
            var shutFirst = valveOpen ? "shut the firing valve and " : "";
            switch (state)
            {
                case OilOut.Unburned:
                    var why = oil.AtomizerOpen ? "Too little atomizer steam" : "Atomizer shut";
                    return new Advice(AdviceLevel.Act, gathered > OilFire.SafeToLight
                        ? $"{why}, fire out: oil's going in unburned ({units.Mass(gathered)} in the box). Shut the firing valve and clear the box with the blower before any atomizer steam: it would flare back."
                        : hot && HasSteam(oil)
                            ? $"{why}, fire out: oil's going in unburned. Shut the firing valve, or open the atomizer now and she relights off the brick."
                            : $"{why}, fire out: oil's going in unburned. Shut the firing valve.");
                case OilOut.NotClear:
                    return new Advice(AdviceLevel.Act, oil.Vapor >= oil.PooledOil
                        ? $"Fire's out, {units.Mass(gathered)} of oil vapor in the box: {shutFirst}blow it out with the blower before you relight, or it flares back."
                        : $"Fire's out, {units.Mass(gathered)} of oil pooled in the pan: {shutFirst}let it drain out, damper open, before you relight, or it flares back.");
            }
            if (Injector(oil.Injectors) is Advice injector && injector.Level == AdviceLevel.Act)
                return injector;
            switch (state)
            {
                case OilOut.NoSteam:
                    return new Advice(AdviceLevel.Act, oil.StandNearby
                        ? "Fire's out and there's no steam for the burner: plug the stand's blower line in and open the stand's valve."
                        : "Fire's out and there's no steam for the burner: tow her to a stand's blower line.");
                case OilOut.ColdOil:
                    return new Advice(AdviceLevel.Watch, $"Fire's out and the oil's too cold to run ({units.Temperature(oil.OilTemperature)}): OIL HEATER open before you relight.");
                case OilOut.NoOil:
                    return new Advice(AdviceLevel.Act, "Fire's out, the firing valve's open and no oil comes: check the tender's oil, or shut the firing valve.");
                case OilOut.BlownOut:
                    return new Advice(AdviceLevel.Act, "The draft blew the fire out: ease the blower or damper, or give her more oil, and she relights off the brick.");
                case OilOut.ShutOff:
                    return new Advice(AdviceLevel.Ok, oil.AtomizerOpen
                        ? "Oil shut off, the brick's hot: crack the firing valve and she relights."
                        : "Oil shut off, the brick's hot: to relight, open the atomizer, then crack the firing valve.");
            }
            if (FiremanBlocksLighting(oil))
                return new Advice(AdviceLevel.Act, $"Fire's out, the brick too cool to relight her: {LightingHow(oil)}.");
            if (oil.Torch > 0f)
                return new Advice(AdviceLevel.Act, $"Lit: crack the firing valve now, atomizer on ({oil.Torch:F0} s).");
            var ready = valveOpen ? "shut the firing valve, " : "";
            ready += oil.BlowerOn ? "" : "blower on, ";
            ready += oil.AtomizerOpen ? "" : "atomizer cracked, ";
            return new Advice(valveOpen ? AdviceLevel.Act : AdviceLevel.Watch,
                $"Fire's out, steam's up, the brick too cool to relight her ({units.Temperature(oil.BrickTemperature)}): {ready}{LightingHow(oil)}.");
        }

        /// <summary>Lighting a cold oil fire, step by step: done steps ticked, the current one lit.</summary>
        public static IReadOnlyList<LightingStep> Steps(OilReading oil, DisplayUnits units = default)
        {
            var done = new[]
            {
                oil.OnSteamLine || oil.BoilerPressure >= DeadBoiler,
                oil.OilTemperature >= RunningOil,
                oil.Vapor + oil.PooledOil <= OilFire.SafeToLight,
                oil.BlowerOn && oil.AtomizerOpen,
                false,
            };
            var titles = new[]
            {
                ("Steam available", "the boiler's own steam, or a shed stand's blower line plugged in with its valve open"),
                ("Oil warm", $"OIL HEATER open; runs from {units.Temperature(OilFire.WarmOil)} (now {units.Temperature(oil.OilTemperature)})"),
                ("Box clear", $"under {units.Mass(OilFire.SafeToLight, "F2")} of vapor and pooled oil (now {units.MassValue(oil.Vapor + oil.PooledOil):F2}); the blower clears vapor, pooled oil drains from the pan"),
                ("Blower on, atomizer cracked", "air through the box, steam at the burner"),
                ("Light it", LightingHow(oil)),
            };
            var current = Array.IndexOf(done, false);
            return titles.Select((t, i) => new LightingStep(t.Item1, t.Item2, done[i] && i < current, i == current)).ToList();
        }

        private static string LightingHow(OilReading oil)
        {
            if (FiremanBlocksLighting(oil))
                return "set the fireman Off while lighting; he keeps the main fire door shut. Turn him back on once lit";
            if (!(oil.DoorOpening > 0f) && oil.Torch <= 0f && oil.BrickTemperature <= OilFire.BrickRelights)
                return "open the main fire door and throw in a burning oiled rag; then crack the firing valve";
            return "throw a burning oiled rag through the main door, then crack the firing valve while it burns; do not pool oil first";
        }

        private static bool FiremanBlocksLighting(OilReading oil) =>
            oil.FiremanActive && oil.Torch <= 0f && oil.BrickTemperature <= OilFire.BrickRelights;

        private static Advice Lighting(OilReading oil, DisplayUnits units)
        {
            var steps = Steps(oil, units);
            var step = steps.Select((s, i) => (s, i)).First(x => x.s.Current).i + 1;
            var of = $"Step {step} of {LightingSteps}";
            switch (step)
            {
                case 1:
                    return new Advice(AdviceLevel.Act, oil.StandNearby
                        ? $"{of}, no steam for the burner: plug the stand's blower line into the fitting on the smokebox and open the stand's valve."
                        : $"{of}, no steam for the burner: tow her to a roundhouse stall or engine shed and plug a stand's blower line into the fitting on the smokebox.", step);
                case 2:
                    return new Advice(AdviceLevel.Watch, $"{of}, warm the oil: OIL HEATER open. It's {units.Temperature(oil.OilTemperature)} and runs from {units.Temperature(OilFire.WarmOil)}.", step);
                case 3:
                    return new Advice(AdviceLevel.Act, oil.Vapor >= oil.PooledOil
                        ? $"{of}, vapor in the box: blow it out with the blower before you light."
                        : $"{of}, oil pooled in the pan: let it drain out a minute or two, damper open, before you light.", step);
                case 4:
                    return new Advice(AdviceLevel.Watch, $"{of}: blower on and the atomizer cracked.", step);
                default:
                    if (FiremanBlocksLighting(oil))
                        return new Advice(AdviceLevel.Act, $"{of}: {LightingHow(oil)}.", step);
                    if (oil.Torch > 0f)
                        return new Advice(AdviceLevel.Act, $"Lit: crack the firing valve now, atomizer on ({oil.Torch:F0} s).", step);
                    return new Advice(AdviceLevel.Watch, oil.BrickTemperature > OilFire.BrickRelights
                        ? $"{of}, the brick's hot: crack the firing valve and she relights."
                        : $"{of}: {LightingHow(oil)}.", step);
            }
        }

        private static Advice? WaterAdvice(float glass, float pressure, IReadOnlyList<InjectorReading> injectors,
            bool waterComingIn, bool fireOut)
        {
            var trouble = Injector(injectors);
            if (glass >= LowGlass || trouble?.Level == AdviceLevel.Act)
                return trouble;

            const string low = "Water's low in the glass. ";
            if (waterComingIn)
                return new Advice(AdviceLevel.Act, low + (fireOut
                    ? "Water is coming in. Wait for the glass to rise before lighting."
                    : "Water is coming in. Ease off until the glass rises."));
            if (injectors?.Any(i => i.State == InjectorState.Working) == true)
                return new Advice(AdviceLevel.Act, low + "The injector is working but no water is getting in. Check the feed and overflow.");
            if (injectors?.Any(i => i.State == InjectorState.Priming) == true)
                return new Advice(AdviceLevel.Act, low + "Keep priming until the injector picks up, then open it up.");
            var start = injectors?.Count > 0 ? injectors.Min(i => i.StartPressure) : InjectorSpec.DefaultStartPressure;
            if (pressure < start || trouble.HasValue)
            {
                var fill = pressure <= BoilerWater.HoseMaxPressure ? "the hand pump or a shed water hose" : "the hand pump";
                return new Advice(AdviceLevel.Act, low + "Too little steam for the injector. " +
                    (fireOut ? $"Use {fill} to fill her before you light the fire." : $"Use {fill}."));
            }
            return new Advice(AdviceLevel.Act, low + (fireOut ? "You have steam. Get the injector on before you relight the fire." : "Ease off and get the injector on."));
        }

        // The worst injector trouble, if any, and what to do about it.
        private static Advice? Injector(IReadOnlyList<InjectorReading> injectors)
        {
            if (injectors == null)
                return null;
            var waiting = false;
            foreach (var injector in injectors)
            {
                switch (injector.State)
                {
                    case InjectorState.LowPressure:
                        waiting = true;
                        break;
                    case InjectorState.Hot:
                        return new Advice(AdviceLevel.Act, injector.SteamValve
                            ? "Injector's too hot to take: hold the steam at Prime to cool it."
                            : "Injector's too hot to take: hold it cracked to cool it.");
                    case InjectorState.NoWater:
                        return new Advice(AdviceLevel.Act, injector.TenderValveShut
                            ? "No water at the injector: open the tender water valve."
                            : injector.WaterValve <= InjectorSpec.OpenThreshold
                                ? "No water at the injector: open the water valve."
                                : "Tender's dry: take water.");
                    case InjectorState.Broken:
                        return new Advice(AdviceLevel.Act, injector.SteamValve
                            ? "Injector's jet broke: steam Off, then Prime till it picks up."
                            : "Injector's jet broke: shut it, then crack it till it picks up.");
                }
            }
            // Open, with too little steam to take: no other line said why
            // nothing was going in (audit 2026-11-09).
            if (waiting)
                return new Advice(AdviceLevel.Watch, "Too little steam for the injector to take: it picks up by itself as the pressure rises.");
            return null;
        }
    }
}
