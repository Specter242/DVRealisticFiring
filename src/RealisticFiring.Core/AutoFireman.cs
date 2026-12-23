using System;

namespace RealisticFiring.Core
{
 public sealed class AutoFireman : AutoFiremanBase
    {
        /// <summary>Coal added to the plan per bar under the target, as a share of the firebox's capacity; twice that taken off per bar over it.</summary>
        public const float PressureGain = 0.1f;

        // He learns from the gauge only with the fire within this share of his
        // mark; the stoker feeds all the burn he plans from this far short of
        // it, and nothing from this far over.
        private const float AtMark = 0.15f;

        /// <summary>Lit, the fire is never thinner than this share of the capacity, nor thicker than the most.</summary>
        public const float MinFire = 0.1f;
        public const float MaxFire = 0.85f;

        /// <summary>
        /// With the engine not working its exhaust draws little, and green
        /// coal piled on that draft only smokes: standing, drifting, or
        /// building for a start he keeps the fire to this share of the
        /// capacity, as a skilled fireman knows to.
        /// </summary>
        public const float IdleFire = 0.2f;

 public const float ColdDraftFire = 0.08f;
        public const float ColdDraftPressure = 5f;

        /// <summary>The blower "has steam" from this much, kg/s: then his usual standing fire.</summary>
        public const float ColdDraftSteam = 0.25f;

        /// <summary>Firing that thin bed, a throw is at most this share of it, and never under a normal shovelful.</summary>
        public const float ThinThrowShare = 0.5f;

        // Firing: a light round, a heavier one when far behind, the time
        // between throws and between rounds, and the door's lead and hold
        // around each throw, in s.
        public const int LightRound = 4;
        public const int HeavyRound = 6;
        public const float ThrowInterval = 2.5f;
        public const float HurriedThrowInterval = 2f;
        public const float RoundGap = 12f;
        public const float HurriedRoundGap = 5f;
        private const float DoorLead = 0.4f;

        /// <summary>With the stoker feeding, he fires by hand only the zones it starves, at most this many shovelfuls a round.</summary>
        public const int StokerRound = 3;

        /// <summary>
        /// A zone carrying more than this many times its share of the bed (the
        /// shares going with the square of each zone's draft, as he fires) and
        /// at least a shovelful over it is a pile, and he levels it with the
        /// rake through the door (<see cref="FireModel.Rake"/>), no oftener
        /// than every <see cref="RakeGap"/> seconds: a thick zone draws less
        /// air, so the thin ones about it burn away first (tracker #99, the
        /// FEF-3's sides at 13 to 14 kg and the rest at 2 to 6).
        /// </summary>
        public const float RakeOver = 1.8f;
        public const float RakeGap = 45f;

        public const float BoostedThrowInterval = 1f;
        private const float BoostedRoundGap = 8f;
        private const float BoostedHurriedRoundGap = 3f;
        private const float BoostStokes = 1.5f;

        /// <summary>He fires no more while the stack is this black (the fire's soot density).</summary>
        public const float BlackSmoke = 0.35f;

        /// <summary>
        /// With the stack black and the bed under his mark, working, he eases
        /// the stoker to this share of what he sees the bed burn rather than
        /// stopping it, opens the blower to <see cref="SmokeWorkingBlower"/>,
        /// and has the door cracked to burn the smoke (tracker #78: stopped about half
        /// the time, the fire 15 to 25 % under his mark, the pressure fell 4 bar
        /// in four minutes). Over his mark he still stops it.
        /// </summary>
        public const float SmokeFeed = 0.75f;
        public const float SmokeWorkingBlower = 0.3f;

        /// <summary>
        /// For the draft, a black stack has cleared when its soot falls under
        /// this: the damper and blower take it as black above
        /// <see cref="BlackSmoke"/> and clear only below this, not each tick
        /// either side of one mark. On one mark the damper flicked between
        /// 0.12 and its smoke floor of 0.4 several times a second at a stop,
        /// the soot held at 0.35 by the draft it opened.
        /// </summary>
        public const float BlackSmokeClears = 0.3f;

        // After a round that smokes, the door is cracked this far for this long.
        // Not working, he cracks it on smoke over SmokeToCrack and shuts it once
        // under SmokeCrackClears; standing on a black stack he opens it wider
        // from StandingSmokeToVent, back to the crack under StandingVentClears.
        private const float SmokeToCrack = 0.2f;
        private const float SmokeCrackClears = 0.12f;
        private const float StandingSmokeToVent = 0.25f;
        private const float StandingVentClears = 0.2f;
        private const float StandingSmokeDoorLimit = 0.5f;
        public const float DoorCrack = 0.15f;

        // Working on a stoker, the door cracked for a darkening stack opens to
        // at most this at black.
        private const float WorkingSmokeDoor = 0.3f;

        private const float SmokeWatch = 60f;
        private const float SmokyStack = 0.1f;
        private const float SmokyStackClears = 0.06f;
        private const float SmokeTrimFrom = 0.15f;
        private const float SmokeTrimRate = 0.01f;
        private const float SmokeTrimMost = 0.3f;

        // Drifting with the pull's heavy fire still on the grate (over his mark
        // by more than AtMark) and the stack darkening (soot over
        // DriftSmokeFrom), he opens the blower wide and the damper, and the
        // door to burn the smoke as standing, short of the safety valve:
        // firemen put the blower on as they shut off. Held back by his damper
        // check over a heavy fire, a drift after a hard pull smoked.
        private const float DriftSmokeFrom = 0.12f;
        private const float DriftSmokeClears = 0.05f;
        public const float CrackTime = 10f;

        // Blower: standing or drifting, raising steam or building the fire,
        // during a round standing, and near the safety valve.
        private const float IdleBlower = 0.3f;

        /// <summary>Under this much work heard the damper checks the fire over his mark, as standing.</summary>
        public const float LightWork = 0.4f;

        // Working with the damper wide, he checks it again only once the work
        // heard is this much under LightWork: cruising at about 40 % it
        // flicked between wide and his check with each beat heard.
        private const float LightWorkBand = 0.05f;

        // The door at rest (shut, cracked, or opened to burn smoke) and the
        // damper: he changes either by this much at least, once what he wants
        // has held that far off this long, and leaves it this long after
        // (HeldSetting). A throw opens the door whatever its rest.
        private const float SettingStep = 0.1f;
        private const float SettingNotice = 2f;
        private const float SettingDwell = 10f;
        private const float KeepAliveBlower = 0.15f;
        private const float RaisingBlower = 1f;
        private const float WarmUpBlower = 0.35f;
        private const float FiringBlower = 0.5f;
        private const float QuietBlower = 0.1f;

        // Not working, the damper closes as the pressure climbs this far over
        // his target, in bar.
        private const float DamperRange = 0.5f;

        // But he has the draft shut this far under where he starts soaking the
        // heat up with feed (SoakMargin), in bar: the draft comes first (ZAWADl,
        // 2026-12-11; tracker #305). On the road his pressure is 0.6 bar under a
        // 15 bar valve, and over the whole range the damper still stood half
        // open, the blower at 0.3, as he filled the boiler.
        private const float DraftLead = 0.1f;

        // How far ahead he reads a climbing needle, in s: the fire he shuts the
        // draft off goes on giving heat a while.
        private const float DraftLook = 8f;

        /// <summary>
        /// With the stack black the damper is no further shut than this: shut
        /// on a heavy fire it smothered and smoked black at a stop (S282 in
        /// game, 2026-10-10: the draft 0.09 kg/s, 100 % smoke).
        /// </summary>
        public const float SmokeDamper = 0.4f;

 public const float SmokeDamperHigh = 0.1f;

        // The pressure counts as high until it falls this far under where
        // it became so (or SoakMargin under the safety valve).
        private const float HighPressureBand = 0.15f;

        /// <summary>A wiggle of the grate every this much work, in s heard at half work or more.</summary>
        public const float WiggleEvery = 720f;

        // A half shake when ash is this share of the bed, with the engine eased,
        // no sooner than this after the last (FiringAdvice asks the player at the same share).
        public const float ShakeAshShare = 0.25f;
        private const float ShakeSpacing = 300f;

        // Clinker in any zone over this share of its reference bed needs a clean.
        internal const float CleanClinkerShare = 0.25f;

        // The stoker: he feeds what he sees the bed burn, read over about
        // BurnWatch s, and brings the fire to his mark over about StokerCatchUp
        // s; reverses a jam at this throttle; and sets the jets from the
        // working setting (master 1.4 bar, fines part open, turned down as the
        // work rises since the draft carries the coal forward), each side's
        // front and back jets thrown where that side runs short (AimLanes).
        // Shut, the master is left cracked so the table keeps cool.
        private const float StokerCatchUp = 40f;
        private const float BurnWatch = 10f;
        private const float JamThrottle = 0.5f;
        private const float WorkingMaster = 0.35f;
        private const float WorkingFront = 0.6f;
        private const float WorkingBack = 0.6f;
        private const float WorkingFines = 0.5f;
        private const float WorkingFrontEasing = 0.1f;
        private const float FinesEasing = 0.2f;
        public const float CrackedMaster = 0.03f;

        // Where he throws each front lane: the stoker's front jet reaches row
        // 2 × its pressure / FrontReach plus about a third of a row a unit of
        // draft, a back jet its corner at BackReach (the firing guide's
        // figures, StokerSpec), the manifold at most ManifoldMost bar. He
        // reckons the draft from the work he hears. Each side's front lane he
        // aims at the row of its side that runs furthest short (the back, the
        // middle, or the front), holding an aim at least LaneDwell seconds and
        // changing it for a row more than a shovelful further short. Steered
        // only by the front row against the back, the lanes piled their coal
        // on the middle row's sides (tracker #99). He aims half a row short of
        // the end rows' middles (LaneReach): aimed at them (0.2 and 1.7 rows)
        // the bed came out flatter still, and with no thin spots to pass air
        // through it a smoky coal on a poor draft smoked black for longer (the
        // bench in FiremanEvenFireReport). A back jet he never opens past
        // where its lane overshoots its corner on to the side's middle row
        // (BackOvershoot, under the stoker's 1.3), and eases toward BackEased
        // as the corner runs over its share, dropping part of its lane under
        // the door.
        private const float FrontReach = 1.6f;
        private const float BackReach = 0.8f;
        private const float ManifoldMost = 4.1f;
        private const float DraftCarry = 0.3f;
        private const float DraftPerWork = 1.5f;
        private const float BackOvershoot = 1.15f;
        private const float BackEased = 0.6f;
        private const float LaneDwell = 10f;
        private const float LeastJet = 0.15f;
        private static readonly float[] LaneReach = { 0.5f, 1f, 1.5f };

        public override void AfterWatch()
        {
            base.AfterWatch();
            roundLeft = 0;
            crackLeft = jetsLeft = firedThisRound = seenBurn = 0f;
            sinceRound = float.PositiveInfinity;
            jetsOpen = false;
        }

        private int roundLeft;
        private float roundClock;
        private float roundInterval;
        private float sinceRound = float.PositiveInfinity;
        private float crackLeft;

        private float jetsLeft;
        private float firedThisRound;
        private bool jetsOpen;
        public const float JetSecondsPerKg = 1.2f;
        public const float LeastJetRun = 30f;
        public const float MostJetRun = 240f;
        private const float JetsSmokeOn = 0.15f;
        private const float JetsSmokeOff = 0.05f;
        // The L&N's trip valve fed the blower whenever the jets ran with the
        // throttle shut (Benton and Engdahl p.41): wide open, or the jets'
        // air outruns a standing box's draft and it blows back.
        private const float JetsBlower = RaisingBlower;
        // Nor do they blow back with the damper this far open or more.
        private const float JetsDamper = 0.7f;

        /// <summary>Under his mark by this much, bar, he spares the jets' steam unless the stack smokes.</summary>
        private const float JetsPressureMargin = 1f;

        /// <summary>Over this much work heard he shuts the jets unless the stack smokes: they reach only part way, for their steam.</summary>
        private const float JetsHardWork = 0.7f;

        /// <summary>Whether he has the jets open.</summary>
        public bool JetsOpen => jetsOpen;
        private float workClock;
        private float sinceShake;
        private float stokerHeavyTime, stokerReverseLeft, stokerReverseCooldown;
        // How fast he sees the bed burn away, kg/s.
        private float seenBurn;
        private bool blackStack, smokeCracked, workCracked, smokeVented, checkingLight, pressureHigh, smokyStack, driftSmoking, heavyDrift, draftOff, draftShut;

        /// <inheritdoc/>
        protected override bool DraftShut => draftShut;

        /// <inheritdoc/>
        protected override bool DraftKept => heavyDrift;

        // The stack's soot as he has watched it over SmokeWatch, and how much lighter he carries his mark for it.
        private float smokeSeen, smokeTrim;
        // The row each side's front lane is aimed at (left, right), and how long.
        private readonly int[] laneRow = { 1, 1 };
        private readonly float[] laneHeld = new float[2];
        // A rake under way (its clock, -1 for none), its zone, and the time since the last.
        private float rakeClock = -1f;
        private GrateZone rakeZone;
        private float sinceRake = float.PositiveInfinity;
        private readonly HeldSetting doorRest = new HeldSetting(SettingStep, SettingNotice, SettingDwell);
        private readonly HeldSetting damper = new HeldSetting(SettingStep, SettingNotice, SettingDwell);

        /// <summary>The coal he wants on the grate, in kg.</summary>
        public float CoalTarget { get; private set; }

        /// <summary>Shovelfuls left in the round he is firing.</summary>
        public int RoundLeft => roundLeft;

        /// <summary>Whether the stack is too black to fire into.</summary>
        public bool WaitingOnSmoke { get; private set; }

        /// <summary>Whether he has the stoker feeding.</summary>
        public bool Stoking { get; private set; }

        /// <summary>Whether he has the stoker eased for a black stack with the bed under his mark (<see cref="SmokeFeed"/>).</summary>
        public bool EasingOnSmoke { get; private set; }

        /// <summary>Whether he has let the stoker's lanes go back to their working throw for a smoky stack at his mark (<see cref="SmokyStack"/>).</summary>
        public bool SmokeLimited => smokyStack;

        /// <summary>How much lighter than the steam asks he carries his mark for a darkening stack, as a share of it.</summary>
        public float SmokeTrim => smokeTrim;

        /// <summary>Whether, drifting with the pull's heavy fire smoking, he has the blower wide and the damper open.</summary>
        public bool DriftDraft => driftSmoking && !pressureHigh;

        /// <summary>Whether he is raking a pile level.</summary>
        public bool Raking => rakeClock >= 0f;

        protected override void SnapshotFire(ref FiremanState s)
        {
            s.CoalTarget = CoalTarget;
            s.SmokeTrim = SmokeTrim;
            s.RoundLeft = RoundLeft;
            s.Raking = Raking;
            s.Stoking = Stoking;
            s.WaitingOnSmoke = WaitingOnSmoke;
            s.EasingOnSmoke = EasingOnSmoke;
            s.SmokeLimited = SmokeLimited;
            s.DriftDraft = DriftDraft;
        }

        protected override void MirrorFire(FiremanState s)
        {
            if (s.Oil)
                return;
            CoalTarget = s.CoalTarget;
            smokeTrim = s.SmokeTrim;
            roundLeft = s.RoundLeft;
            rakeClock = s.Raking ? 0f : -1f;
            Stoking = s.Stoking;
            WaitingOnSmoke = s.WaitingOnSmoke;
            EasingOnSmoke = s.EasingOnSmoke;
            smokyStack = s.SmokeLimited;
            // DriftDraft is the two together.
            driftSmoking = s.DriftDraft;
            pressureHigh = false;
        }

        public FiremanActions Step(float dt, FireModel fire, FiremanReadings r)
        {
            if (fire == null)
                throw new ArgumentNullException(nameof(fire));
            var actions = new FiremanActions { Notices = Notices(fire, r), StokerDirection = StokerDirection.Forward };
            if (Mode == FiremanMode.Off || !(dt > 0f) || (fire.StarterMass > 0f && fire.BurningMass < 0.5f))
            {
                roundLeft = 0;
                rakeClock = -1f;
                laneRow[0] = laneRow[1] = 1;
                laneHeld[0] = laneHeld[1] = 0f;
                EasingOnSmoke = false;
                stokerHeavyTime = stokerReverseLeft = stokerReverseCooldown = seenBurn = 0f;
                blackStack = smokeCracked = workCracked = smokeVented = checkingLight = pressureHigh = smokyStack = driftSmoking = heavyDrift = draftOff = draftShut = false;
                smokeSeen = smokeTrim = 0f;
                doorRest.Reset();
                damper.Reset();
                return actions;
            }

            var j = Perceive(dt, r, fire.Efficiency);
            // Black above BlackSmoke, clear only under BlackSmokeClears.
            blackStack = fire.SootDensity > BlackSmoke || blackStack && fire.SootDensity >= BlackSmokeClears;
            Fire(dt, fire, r, j, ref actions);
            if (actions.ClearStokerTable) actions.Door = 1f;
            // The door wide for a throw or the stoker's table, or at rest.
            var open = actions.Door >= 1f;
            Blower(dt, fire, r, j, ref actions);
            if (open)
            {
                doorRest.Idle(dt);
                actions.Door = 1f;
            }
            else
            {
                actions.Door = doorRest.Hold(actions.Door, dt);
            }
            // The jets after the door is settled: shut while it is open.
            Jets(dt, fire, r, j, ref actions);
            Water(dt, fire.FireOn, r, j, ref actions);
            Grate(dt, fire, ref actions);
            return actions;
        }

        private void Fire(float dt, FireModel fire, FiremanReadings r, Judgement j, ref FiremanActions actions)
        {
            var p = fire.Parameters;
            var coal = fire.CoalMass;
            var least = MinFire * p.MaxCoalCapacity;
            // At the safety valve, only the minimum live bed needs rescuing.
            var lifting = r.Pressure >= r.SafetyValve - LiftMargin;

            // He learns what the fire really gives from the gauge (door air,
            // green coal warming, ash), with the fire at his mark.
            var atMark = fire.FireOn && CoalTarget > 0f && Math.Abs(coal - CoalTarget) <= AtMark * CoalTarget;
            LearnFromGauge(dt, r, j, atMark, lifting, WaitingOnSmoke);

            // Pressure still checks the fire while preparing for work ahead.
            var error = PressureTarget - r.Pressure;
            var rate = fire.Efficiency.RateFor(PlannedSteam * SteamHeat * Trim);
            // The booster idling or blowing its cocks, standing, is steam like the auxiliaries' (#351).
            var auxiliary = Math.Max(0f, r.AuxiliarySteam) + HeardBooster;
            var target = rate * p.BurnTime
                         + PressureGain * p.MaxCoalCapacity * (error > 0f ? error : j.Building ? 0f : 2f * error);
            var coldBoiler = r.ThermalShockEnabled && r.BoilerTemperature > 0f && r.BoilerTemperature < BoilerThermalShock.WarmTemperature;
            var warmingTooFast = r.ThermalShockEnabled && r.WarmingTooFast && !j.Working;
            var protectSuperheater = r.SuperheaterCareEnabled && r.SuperheaterHot && !j.Working && r.Throttle < Drifting.CrackedThrottle;
            // Not working, a thin fire, but standing as much more as the
            // auxiliaries' steam needs: their exhaust and the blower draw it.
            // Building for a start, the blower he opens is for the fire.
            if (!j.Working)
                target = Math.Min(target, IdleFire * p.MaxCoalCapacity
                                          + (j.Building || coldBoiler ? 0f : fire.Efficiency.RateFor(auxiliary * SteamHeat * Trim) * p.BurnTime));
            // Raising steam standing under the game's accelerated startup, before the blower has steam: a thin, bright
            // fire on natural draft. Without the speedup (Steam Startup 2,500 %) a thin fire never raises steam (the
            // JK3 stalled at 1.6 bar), so there he keeps his usual standing fire.
            var thinStart = !j.Working && r.Standing && r.StartupMultiplier > 1.01f && r.Pressure < ColdDraftPressure
                            && auxiliary < ColdDraftSteam;
            if (thinStart)
            {
                target = Math.Min(target, ColdDraftFire * p.MaxCoalCapacity);
                least = Math.Min(least, ColdDraftFire * p.MaxCoalCapacity);
            }
            if (warmingTooFast || protectSuperheater)
                target = least;
            // Only the working stack counts: a drift's or a stand's smoke is the pull's fire burning down,
            // and carried into the next pull it let the lanes go there (job 3472).
            smokeSeen += ((j.Working ? fire.SootDensity : 0f) - smokeSeen) * Math.Min(1f, dt / SmokeWatch);
            smokyStack = smokeSeen > SmokyStack || smokyStack && smokeSeen >= SmokyStackClears;
            smokeTrim = j.Working && fire.SootDensity > SmokeTrimFrom
                ? Math.Min(SmokeTrimMost, smokeTrim + SmokeTrimRate * dt)
                : Math.Max(0f, smokeTrim - 0.25f * SmokeTrimRate * dt);
            if (j.Working)
                target *= 1f - smokeTrim;
            CoalTarget = Clamp(target, least, MaxFire * p.MaxCoalCapacity);

            WaitingOnSmoke = fire.SootDensity > BlackSmoke && coal > least;
            // With the tender dry he puts the shovel down at once.
            var outOfWater = r.TenderWater <= 0f;
            if (outOfWater)
                roundLeft = 0;

            var boost = Math.Max(1f, r.StartupMultiplier);
            // Both ways of adding coal obey the same smoke and pressure stops.
            // Below the minimum live bed, the pressure stop still permits rescue.
            var mayFire = !WaitingOnSmoke && (!lifting || coal < least) && !warmingTooFast && !protectSuperheater;
            // But working with the bed under his mark, a black stack eases the
            // stoker rather than stopping it (SmokeFeed): stopped, the fire
            // fell further under his mark at each black spell and the pressure
            // with it. Over his mark it stops, as before: that is overfiring.
            EasingOnSmoke = r.HasStoker && blackStack && j.Working && coal < CoalTarget && coal > least
                            && !lifting && !warmingTooFast && !protectSuperheater;
            Stoking = r.HasStoker && (j.Working || boost >= BoostStokes && !coldBoiler) && fire.FireOn && !outOfWater
                      && Mode != FiremanMode.KeepAlive && (mayFire || EasingOnSmoke);
            // He watches the bed burn away (the startup boost's quicker burning with it).
            seenBurn += (Math.Max(0f, fire.ConsumptionRate) - seenBurn) * Math.Min(1f, dt / BurnWatch);
            if (r.HasStoker)
                Stoker(dt, fire, r, boost * rate, coal, ref actions);

            sinceRound += dt;
            crackLeft = Math.Max(0f, crackLeft - dt);
            // A thin fire is fired light: a throw no more than half of it, never under a normal shovelful (6 kg throws on
            // the S060's 7 kg thin bed starved its start, 11.6 min against 5.6; on the S282's 12 kg they did well).
            var shovel = Math.Max(0.1f, thinStart
                ? Math.Min(r.ShovelMass, Math.Max(ShovelSize.Normal, ThinThrowShare * ColdDraftFire * p.MaxCoalCapacity))
                : r.ShovelMass);
            // With the stoker feeding he fires only the zones it starves (most
            // often the middle column, which its lanes mostly miss), up to
            // StokerRound a round, and none with the bed half his margin over
            // his mark; otherwise, or with the start-up boost
            // burning faster than a stoker feeds, the whole of what the fire is
            // short.
            var boosted = boost > 1.01f;
            var corners = Stoking && !boosted;
            var deficit = corners ? (coal < (1f + 0.5f * AtMark) * CoalTarget ? ZoneShortfall(fire, CoalTarget) : 0f) : CoalTarget - coal;
            // Re-read the gauge between throws instead of finishing a round
            // ordered before the pressure rose or the demand eased.
            if (roundLeft > 0 && (lifting && coal >= least || deficit < 0.5f * shovel))
            {
                roundLeft = 0;
                sinceRound = 0f;
            }
            // Far behind with the engine working he hurries; with it not
            // working the draft could not take a hurried round.
            var far = !Stoking && j.Working && (deficit > HeavyRound * shovel || r.Pressure < PressureTarget - .5f);
            // Larger shovelfuls take longer to handle; the accelerated startup
            // remains a separate aid, keeping its original cadence.
            var massTime = boosted ? 1f : Math.Max(1f, shovel / ShovelSize.Normal);
            var rest = boosted ? (far ? BoostedHurriedRoundGap : BoostedRoundGap)
                : (far ? HurriedRoundGap : RoundGap) * massTime;
            // A pile he levels with the rake before he fires again: the
            // door open as for a throw, the rake at its middle.
            sinceRake += dt;
            if (rakeClock < 0f && roundLeft == 0 && fire.FireOn && !WaitingOnSmoke && sinceRake >= RakeGap
                && sinceRound >= 2f * DoorLead && Pile(fire, shovel) is GrateZone pile)
            {
                rakeZone = pile;
                rakeClock = 0f;
            }
            if (rakeClock >= 0f)
            {
                var before = rakeClock;
                rakeClock += dt;
                if (before < DoorLead && rakeClock >= DoorLead)
                    actions.Rake = rakeZone;
                actions.Door = rakeClock < 2f * DoorLead ? 1f : 0f;
                if (rakeClock >= 2f * DoorLead)
                {
                    rakeClock = -1f;
                    sinceRake = 0f;
                }
                return;
            }

            if (roundLeft == 0 && fire.FireOn && !outOfWater && mayFire
                && deficit >= (corners ? 1f : 0.5f) * shovel && r.TenderCoal >= shovel
                && sinceRound >= rest / boost)
            {
                var most = corners ? StokerRound : far || boosted ? HeavyRound : LightRound;
                roundLeft = Math.Max(1, Math.Min(most, (int)Math.Round(deficit / shovel)));
                roundInterval = Math.Max(boosted ? BoostedThrowInterval : 0f, (far ? HurriedThrowInterval : ThrowInterval) * massTime / boost);
                roundClock = 0f;
            }

            if (roundLeft > 0)
            {
                // Each throw comes a door's lead into its interval; the door
                // is open from the lead before it to the lead after.
                // Wait without throwing away the rest of the round. Restarting
                // its full rest after each smoky shovel can starve a working
                // fire. He waits with the door shut between throws: one he has
                // opened the door for he throws, not shutting it mid-swing as
                // the stack flicks either side of black.
                if (WaitingOnSmoke && roundClock >= 2f * DoorLead)
                {
                    actions.Door = DoorCrack;
                    return;
                }
                var before = roundClock;
                roundClock += dt;
                var throwAt = DoorLead;
                if (before < throwAt && roundClock >= throwAt)
                {
                    actions.Shovelful = Math.Min(shovel, Math.Max(0f, r.TenderCoal));
                    actions.Aim = fire.NeediestZone();
                    firedThisRound += actions.Shovelful;
                }
                actions.Door = roundClock < 2f * DoorLead ? 1f : 0f;
                if (roundClock >= roundInterval)
                {
                    roundClock -= roundInterval;
                    roundLeft--;
                    if (roundLeft == 0)
                    {
                        sinceRound = 0f;
                        // With jets, they burn the round's smoke with the door shut.
                        crackLeft = fire.Jets == null && fire.SmokeDensity > SmokeToCrack ? CrackTime : 0f;
                        if (fire.Jets != null)
                            jetsLeft = Clamp(JetSecondsPerKg * firedThisRound, LeastJetRun, MostJetRun);
                        firedThisRound = 0f;
                    }
                }
            }
            if (roundLeft == 0)
            {
                // Cracked after a smoky round, to burn the smoke of a fire the
                // exhaust no longer draws (until it has cleared), or to cool
                // the fire off the safety valve; with over-fire jets they burn
                // the smoke instead.
                smokeCracked = !j.Working && fire.Jets == null
                               && (fire.SmokeDensity > SmokeToCrack || smokeCracked && fire.SmokeDensity >= SmokeCrackClears);
                workCracked = j.Working && r.HasStoker && fire.Jets == null
                              && (fire.SootDensity > SmokeToCrack || workCracked && fire.SootDensity >= SmokeCrackClears);
                actions.Door = fire.FireOn && (crackLeft > 0f || smokeCracked || lifting) ? DoorCrack : 0f;
                if (workCracked && fire.FireOn)
                    actions.Door = Math.Max(actions.Door, DoorCrack + (WorkingSmokeDoor - DoorCrack)
                        * Clamp((fire.SootDensity - SmokeToCrack) / (BlackSmoke - SmokeToCrack), 0f, 1f));
            }
        }

        // The stoker: run to hold the fire at his mark while the engine works,
        // its jets set for the work and steered to where the bed runs short;
        // reversed a few turns when it jams; shut standing, the master cracked.
        private static void WorkingJets(ref FiremanActions actions)
        {
            actions.MasterJet = GlobeValve.BevelDisc.LiftForFlow(WorkingMaster);
            actions.LeftFrontJet = actions.RightFrontJet = GlobeValve.PlugThrottling.LiftForFlow(WorkingFront);
            actions.LeftBackJet = actions.RightBackJet = GlobeValve.PlugThrottling.LiftForFlow(WorkingBack);
            actions.FinesJet = GlobeValve.PlugThrottling.LiftForFlow(WorkingFines);
        }

        private void Stoker(float dt, FireModel fire, FiremanReadings r, float planned, float coal, ref FiremanActions actions)
        {
            var clearTable = r.StokerTableLoaded && r.TenderWater > 0f && fire.FireOn;
            stokerReverseCooldown = Math.Max(0f, stokerReverseCooldown - dt);
            // A sustained high gauge and slow engine are observable overload,
            // even before a stall. A full table needs the hook instead.
            var throttleFlow = GlobeValve.PlugThrottling.Flow(r.StokerThrottle);
            var heavy = Stoking && !clearTable && r.StokerRunningForward && throttleFlow > .2f
                && r.StokerEngineSpeed > .05f && r.StokerEngineSpeed < .8f * throttleFlow
                && r.StokerEnginePressure > r.StokerWorkingPressure * throttleFlow + .5f;
            stokerHeavyTime = heavy && stokerReverseCooldown <= 0f ? stokerHeavyTime + dt : 0f;
            if (stokerHeavyTime >= 8f)
            {
                stokerReverseLeft = 8f;
                stokerReverseCooldown = 60f;
                stokerHeavyTime = 0f;
            }
            if (r.StokerJammed || stokerReverseLeft > 0f)
            {
                // Hard jams take priority. Otherwise reverse a few turns to
                // relieve the load, then give the forward feed time to settle.
                stokerReverseLeft = r.StokerJammed ? 0f : Math.Max(0f, stokerReverseLeft - dt);
                actions.StokerDirection = StokerDirection.Reverse;
                actions.StokerThrottle = GlobeValve.PlugThrottling.LiftForFlow(JamThrottle);
                WorkingJets(ref actions);
                return;
            }
            if (!Stoking)
            {
                actions.MasterJet = CrackedMaster;
                if (clearTable)
                {
                    WorkingJets(ref actions);
                    actions.MasterJet = GlobeValve.BevelDisc.LiftForFlow(WorkingMaster + .08f);
                    actions.ClearStokerTable = true;
                }
                return;
            }
            // At his mark he feeds what he sees the bed burn, and brings the
            // bed to the mark over StokerCatchUp. Short of it he feeds up to
            // the burn he plans, for the work coming, all of it from AtMark
            // short; over it he feeds less than the bed burns, none from AtMark
            // over, and lets it burn down. Fed for the planned burn whatever
            // the bed, a fire that burned less than he planned (the draft
            // short of the plan, or the plan run past the fire's most) sat the
            // shortfall times StokerCatchUp over his mark: the FEF-3's box
            // filled to the brim at a third's work after a hard pull, the
            // stoker never shut (a Nexus report, 1.25.0: "he'll trim it down
            // to 35% but not fully off which leads to a constant building fire").
            var full = Math.Max(0.01f, r.StokerFullFeed);
            var off = (coal - CoalTarget) / Math.Max(0.1f, AtMark * CoalTarget);
            var feed = off >= 0f ? seenBurn * Math.Max(0f, 1f - off) : seenBurn + Math.Max(0f, planned - seenBurn) * Math.Min(1f, -off);
            // As the stack darkens toward black he catches up the more slowly,
            // none at black: the catching up after a black spell, at once and
            // in full, sent it black again.
            var catchUp = (CoalTarget - coal) / (full * StokerCatchUp);
            if (catchUp > 0f)
                catchUp *= 1f - Clamp((fire.SootDensity - SmokeToCrack) / (BlackSmoke - SmokeToCrack), 0f, 1f);
            var wantedFeed = EasingOnSmoke
                // A black stack under his mark: less than the bed burns, no catching up, until it clears.
                ? Clamp(SmokeFeed * seenBurn / full, 0f, 1f)
                : Clamp(feed / full + catchUp, 0f, 1f);

            // Each side's lanes thrown where that side runs short.
            var masterFlow = WorkingMaster;
            AimLanes(dt, fire, r, ref actions);
            actions.FinesJet = GlobeValve.PlugThrottling.LiftForFlow(Clamp(WorkingFines - FinesEasing * HeardWork, 0.2f, 0.8f));
            if (clearTable)
            {
                // He sees the coal collecting: ease the screw, strengthen
                // the jets slightly, and use the hook through the open door.
                wantedFeed = Math.Min(wantedFeed, .45f);
                masterFlow = WorkingMaster + .08f;
                actions.ClearStokerTable = true;
            }
            actions.StokerThrottle = GlobeValve.PlugThrottling.LiftForFlow(wantedFeed);
            actions.MasterJet = GlobeValve.BevelDisc.LiftForFlow(masterFlow);
        }

        // The zone furthest over its share of the bed, if it carries more than
        // RakeOver times that share and a shovelful over it: shares go as the
        // square of each zone's draft, as NeediestZone weighs them.
        private static GrateZone? Pile(FireModel fire, float shovel)
        {
            var weights = 0f;
            for (var i = 0; i < GrateLayout.ZoneCount; i++)
                weights += fire.DraftWeight((GrateZone)i) * fire.DraftWeight((GrateZone)i);
            if (!(weights > 0f))
                return null;
            var coal = fire.CoalMass;
            GrateZone? pile = null;
            var most = RakeOver;
            for (var i = 0; i < GrateLayout.ZoneCount; i++)
            {
                var weight = fire.DraftWeight((GrateZone)i);
                var share = coal * weight * weight / weights;
                var held = fire.Zones[i].Coal;
                if (share > 0f && held - share >= shovel && held / share > most)
                {
                    most = held / share;
                    pile = (GrateZone)i;
                }
            }
            return pile;
        }

        // The zone furthest short of its share of the coal he wants, by how
        // much, in kg: shares go as the square of each zone's draft, as
        // NeediestZone weighs them.
        private static float ZoneShortfall(FireModel fire, float wanted)
        {
            var weights = 0f;
            for (var i = 0; i < GrateLayout.ZoneCount; i++)
                weights += fire.DraftWeight((GrateZone)i) * fire.DraftWeight((GrateZone)i);
            var shortest = 0f;
            for (var i = 0; i < GrateLayout.ZoneCount; i++)
            {
                var weight = fire.DraftWeight((GrateZone)i);
                var share = weights > 0f ? wanted * weight * weight / weights : wanted / GrateLayout.ZoneCount;
                shortest = Math.Max(shortest, share - fire.Zones[i].Coal);
            }
            return shortest;
        }

        // Each side column's lanes: the front jet thrown to the row of that
        // side furthest short of its share of the bed (held a while,
        // changed for a row a shovelful further short), the back jet to its
        // corner while that runs short, eased to drop part of its lane under
        // the door (the middle column) as the corner runs over, and never so
        // hard that it overshoots into the side's middle row.
        private void AimLanes(float dt, FireModel fire, FiremanReadings r, ref FiremanActions actions)
        {
            var weights = 0f;
            for (var i = 0; i < GrateLayout.ZoneCount; i++)
                weights += fire.DraftWeight((GrateZone)i) * fire.DraftWeight((GrateZone)i);
            var manifold = WorkingMaster * Math.Min(ManifoldMost, Math.Max(0.1f, r.Pressure - 1f));
            var carry = DraftCarry * Math.Min(1.5f, DraftPerWork * HeardWork);
            var margin = Math.Max(1f, r.ShovelMass);
            // Shares of the bed as it is: where it is thin, not how far all of
            // it is short of his mark (the stoker's throttle sees to that).
            var bed = fire.CoalMass;
            for (var side = 0; side < 2; side++)
            {
                var column = side == 0 ? 0 : GrateLayout.Columns - 1;
                float Short(int row)
                {
                    var zone = GrateLayout.At(row, column);
                    var weight = fire.DraftWeight(zone);
                    var share = weights > 0f ? bed * weight * weight / weights : bed / GrateLayout.ZoneCount;
                    return share - fire.Zones[(int)zone].Coal;
                }

                laneHeld[side] += dt;
                var best = laneRow[side];
                for (var row = 0; row < GrateLayout.Rows; row++)
                {
                    if (Short(row) > Short(best))
                        best = row;
                }
                if (best != laneRow[side] && laneHeld[side] >= LaneDwell && Short(best) > Short(laneRow[side]) + margin)
                {
                    laneRow[side] = best;
                    laneHeld[side] = 0f;
                }
                var front = Clamp((LaneReach[laneRow[side]] - carry) * FrontReach / 2f / manifold, LeastJet, 1f);
                // A smoky stack: the lane's working throw, the bed left to pile (SmokyStack).
                if (smokyStack && Math.Abs(fire.CoalMass - CoalTarget) <= AtMark * CoalTarget)
                    front = Clamp(WorkingFront - WorkingFrontEasing * HeardWork, LeastJet, 1f);

                var corner = GrateLayout.At(0, column);
                var cornerWeight = fire.DraftWeight(corner);
                var cornerShare = Math.Max(0.1f, weights > 0f ? bed * cornerWeight * cornerWeight / weights : bed / GrateLayout.ZoneCount);
                var cornerShort = Short(0) / cornerShare;
                var backReach = BackOvershoot + Math.Min(0f, Math.Max(-1f, cornerShort)) * (BackOvershoot - BackEased);
                var back = Clamp((backReach - carry) * BackReach / manifold, LeastJet, 1f);
                var frontLift = GlobeValve.PlugThrottling.LiftForFlow(front);
                var backLift = GlobeValve.PlugThrottling.LiftForFlow(back);
                if (side == 0)
                {
                    actions.LeftFrontJet = frontLift;
                    actions.LeftBackJet = backLift;
                }
                else
                {
                    actions.RightFrontJet = frontLift;
                    actions.RightBackJet = backLift;
                }
            }
        }

        private void Blower(float dt, FireModel fire, FiremanReadings r, Judgement j, ref FiremanActions actions)
        {
            var wanted = 1f;
            var now = false;
            Draft(fire, r, j, ref actions, ref wanted, ref now);
            actions.Damper = damper.Hold(wanted, dt, now);
            // Off as far as the smoke, the door or a round lets him.
            draftShut = actions.Blower <= QuietBlower && actions.Damper <= (blackStack ? SmokeDamper : SmokeDamperHigh);
        }

        // The blower, the damper he wants (now: at once, not settled), and
        // the door opened standing to burn the smoke.
        private void Draft(FireModel fire, FiremanReadings r, Judgement j, ref FiremanActions actions, ref float damperWanted, ref bool now)
        {
            if (!fire.FireOn)
                return;
            var coldBoiler = r.ThermalShockEnabled && r.BoilerTemperature > 0f && r.BoilerTemperature < BoilerThermalShock.WarmTemperature;
            var warmingTooFast = r.ThermalShockEnabled && r.WarmingTooFast && !j.Working;
            var protectSuperheater = r.SuperheaterCareEnabled && r.SuperheaterHot && !j.Working && r.Throttle < Drifting.CrackedThrottle;
            if (protectSuperheater)
            {
                damperWanted = 0f;
                heavyDrift = draftOff = false;
                now = true;
                actions.Blower = GlobeValve.BevelDisc.LiftForFlow(QuietBlower);
                return;
            }
            var smoking = blackStack;
            checkingLight = j.Working
                ? HeardWork < LightWork - LightWorkBand || checkingLight && HeardWork < LightWork
                : !j.Building;
            var shutAt = PressureTarget + DamperRange;
            pressureHigh = r.Pressure >= Math.Min(r.SafetyValve - LiftMargin, shutAt)
                           || pressureHigh && r.Pressure >= Math.Min(r.SafetyValve - SoakMargin, shutAt - HighPressureBand);
            heavyDrift = !j.Working && !r.Standing && fire.CoalMass > (1f + AtMark) * CoalTarget;
            // Worked out before the working return, so it clears as the steam goes on.
            driftSmoking = heavyDrift && (fire.SootDensity > DriftSmokeFrom || driftSmoking && fire.SootDensity >= DriftSmokeClears);
            smokeVented = !j.Working && (r.Standing || heavyDrift)
                          && (fire.SootDensity > StandingSmokeToVent || smokeVented && fire.SootDensity >= StandingVentClears);
            // Not working and near where he would soak, he takes the draft off
            // altogether, and leaves it off until the pressure is back at his mark.
            var foreseen = r.Pressure + DraftLook * Math.Max(0f, PressureTrend);
            draftOff = !j.Working && checkingLight && !heavyDrift
                       && (foreseen >= Math.Min(shutAt, r.SafetyValve - SoakMargin - DraftLead) || draftOff && r.Pressure > PressureTarget);
            // Smoke coming, he keeps some draft rather than shut the damper and
            // open it again on a black stack.
            if (checkingLight)
                damperWanted = Clamp(draftOff ? 0f : 1f - (r.Pressure - PressureTarget) / DamperRange,
                    smoking || draftOff && smokeVented ? pressureHigh ? SmokeDamperHigh : fire.Jets != null ? JetsDamper : SmokeDamper : 0f, 1f);
            if (warmingTooFast)
                damperWanted = Math.Min(damperWanted, 0.25f);
            // At once: draft for a black stack and for the engine working
            // past light work, and a step or more shut with the safety valve
            // about to lift. Shutting at once off the smoke's opening
            // whenever the pressure was over his mark, kept alive, it went
            // back within seconds 94 times in four hours.
            var held = damper.Value;
            now = !float.IsNaN(held)
                  && (fire.SootDensity > BlackSmoke && damperWanted > held
                      || j.Working && !checkingLight && damperWanted > held
                      || r.Pressure >= r.SafetyValve - LiftMargin && damperWanted <= held - SettingStep
                      || warmingTooFast && damperWanted <= held - SettingStep);
            if (j.Working)
            {
                // Working, the exhaust draws the fire; the blower helps only a
                // black stack over a bed he is keeping up (the stoker eased,
                // not stopped), short of the pressure where it would lift.
                if (EasingOnSmoke && !pressureHigh && r.Pressure < r.SafetyValve - SoakMargin)
                    actions.Blower = GlobeValve.BevelDisc.LiftForFlow(SmokeWorkingBlower);
                return;
            }
            var blower = Mode == FiremanMode.KeepAlive ? KeepAliveBlower : IdleBlower;
            if (r.Standing && (j.Building || r.Pressure < PressureTarget - 1f))
                blower = coldBoiler ? WarmUpBlower : RaisingBlower;
            // Through a round he fires standing, not each throw's moment.
            if (roundLeft > 0 || actions.Door > DoorCrack)
                blower = Math.Max(blower, coldBoiler ? WarmUpBlower : FiringBlower);
            // A black stack standing wants draft to burn its smoke.
            if (smoking)
                blower = Math.Max(blower, IdleBlower);
            // Pressure protection and cold-boiler care win over firing and smoke-clearing draft.
            // Use the secondary-air door below to clear smoke at a full boiler.
            // Cracked then only for the smoke or an open door, not to draw the fire.
            if (draftOff || r.Pressure >= r.SafetyValve - SoakMargin)
                blower = smoking || roundLeft > 0 || actions.Door > DoorCrack ? QuietBlower : 0f;
            else if (warmingTooFast)
                blower = Math.Min(blower, QuietBlower);
            // Drifting with the pull's heavy fire: the damper no further shut
            // than for a black stack, and while it smokes (DriftSmokeFrom, clear
            // under DriftSmokeClears) the blower wide and the damper open, short
            // of the safety valve (his high-pressure mark, which clears only a
            // little under it). Opened and checked by the smoke and the
            // pressure turn about, the damper went wide and shut every half
            // minute; on the safety valve's own mark, every few seconds.
            if (heavyDrift && !pressureHigh && !warmingTooFast)
            {
                damperWanted = Math.Max(damperWanted, driftSmoking ? 1f : SmokeDamper);
                if (driftSmoking)
                    blower = RaisingBlower;
            }
            actions.Blower = GlobeValve.BevelDisc.LiftForFlow(blower);
            // At a stop, use secondary air to burn the remaining tar before
            // it becomes a prolonged dark stack. More blower would force
            // the coal bed and lift the safety valve on an already full boiler.
            if (smokeVented && fire.Jets == null && actions.Door <= DoorCrack)
            {
                var smoke = Clamp((fire.SootDensity - StandingVentClears) / (BlackSmoke - StandingVentClears), 0f, 1f);
                actions.Door = DoorCrack + (StandingSmokeDoorLimit - DoorCrack) * smoke;
            }
        }

        private void Jets(float dt, FireModel fire, FiremanReadings r, Judgement j, ref FiremanActions actions)
        {
            if (fire.Jets == null || !fire.FireOn)
            {
                jetsLeft = 0f;
                jetsOpen = false;
                actions.OverFireJets = 0f;
                return;
            }
            jetsLeft = Math.Max(0f, jetsLeft - dt);
            var smoking = fire.SootDensity > (jetsOpen ? JetsSmokeOff : JetsSmokeOn);
            var want = jetsLeft > 0f || smoking;
            // Not with the damper shut for the draft off: the box would blow back.
            if (roundLeft > 0 || actions.Door > 0.5f * DoorCrack || !j.Working && actions.Damper < JetsDamper)
                want = false;
            else if (!smoking && (r.Pressure < PressureTarget - JetsPressureMargin || j.Working && HeardWork > JetsHardWork))
                want = false;
            jetsOpen = want;
            actions.OverFireJets = want ? 1f : 0f;
            if (want && (!j.Working || HeardWork < LightWork))
                actions.Blower = Math.Max(actions.Blower, GlobeValve.BevelDisc.LiftForFlow(JetsBlower));
        }

        private void Grate(float dt, FireModel fire, ref FiremanActions actions)
        {
            sinceShake += dt;
            // Work heard, at half work or more counting in full.
            workClock += dt * Clamp(HeardWork / 0.5f, 0f, 1f);
            if (!fire.FireOn || roundLeft > 0 || rakeClock >= 0f)
                return;
            // A dull red fire: ash. He shakes it with the engine eased.
            var bed = fire.CoalMass + fire.AshMass;
            if (bed > 0f && fire.AshMass / bed > ShakeAshShare
                && HeardWork <= WorkingShare && sinceShake >= ShakeSpacing)
            {
                actions.Shake = ShakeStroke.Shake;
                sinceShake = 0f;
                workClock = 0f;
            }
            else if (workClock >= WiggleEvery)
            {
                actions.Shake = ShakeStroke.Wiggle;
                sinceShake = 0f;
                workClock = 0f;
            }
        }

        private static FiremanNotice Notices(FireModel fire, FiremanReadings r)
        {
            var notices = WaterNotices(r);
            // By index: this runs every step, and a foreach here allocates an enumerator.
            var zones = fire.Zones;
            for (var i = 0; i < zones.Count; i++)
            {
                if (zones[i].Clinker > CleanClinkerShare * fire.ReferenceZoneMass)
                {
                    notices |= FiremanNotice.CleanFire;
                    break;
                }
            }
            if (fire.AshpanFill >= 0.5f)
                notices |= FiremanNotice.EmptyAshpan;
            if (r.TenderCoal < Math.Max(0.1f, r.ShovelMass))
                notices |= FiremanNotice.TenderCoalOut;
            if (!fire.FireOn)
                notices |= FiremanNotice.FireOut;
            return notices;
        }
    }
}
