using System;

namespace RealisticFiring.Core
{
 public sealed class AutoOilFireman : AutoFiremanBase
    {
        /// <summary>Oil added per bar under his pressure, as a share of the fire's most; twice that taken off per bar over.</summary>
        public const float OilPressureGain = 0.15f;

        /// <summary>
        /// Lit, he keeps at least this share of the valve open on cold brick,
        /// and this on brick glowing white-hot, as he sees it through the peep
        /// hole: a light fire on cold brick blows out at a slip or a sudden
        /// throttle, where hot brick holds a small one.
        /// </summary>
        public const float LeastFireColdBrick = 0.1f;
        public const float LeastFireHotBrick = 0.03f;

        /// <summary>
        /// The atomizing he aims for, over what the oil needs: steady
        /// yellow-white through the peep hole. Spitting and smoky orange is
        /// too little; a throbbing drum, from 2.5 times, too much.
        /// </summary>
        public const float AtomizingGoal = 1.3f;

        // He trims the atomizer toward the goal by this much a second per
        // unit he sees off it, at most this far from what he reckons the oil
        // takes.
        private const float AtomizerTrimRate = 0.3f;
        private const float AtomizerTrimMost = 0.5f;

        /// <summary>The oil he keeps, in °C: 45 to 80 runs well; warmer sputters, colder hardly runs.</summary>
        public const float OilGoal = 60f;

        // The heater cracked holds warm oil; each degree short opens it this much more.
        private const float HeaterHold = 0.05f;
        private const float HeaterPerDegree = 0.08f;

        // The stack as he sees it (the smoke's darkness): grey or black from
        // this, clear (too much air) under this, a light haze between; he
        // moves the damper and blower this fast toward the haze, per second.
        // He judged by the air's excess before, which he cannot see, and
        // called a haze black (2901 in game, 2026-10-10).
        public const float BlackSmoke = 0.3f;
        public const float ClearSmoke = 0.1f;
        private const float AirStep = 0.15f;
        private const float LeastDamper = 0.2f;

        // Black, the oil is more than the air burns: he cuts the valve back
        // this fast, in its travel a second, until it clears, and once it has
        // stayed clear this long, in s, lets it back up this fast as the air
        // comes (2901 in game, 2026-10-10: half the oil unburned and black for
        // most of a minute pulling away).
        private const float BlackCut = 0.05f;
        private const float CapHold = 15f;
        private const float CapRecover = 0.005f;

        // The cap is for the air he had when the stack went black. The draft
        // comes with the exhaust, so as he hears the engine work harder he
        // lets the cap up with it, a share of the valve's travel for each
        // share of full work, once the work has risen this much since; and a
        // clear stack is air to spare, so he opens it this fast, in its travel
        // a second, at once. Waiting out the hold and the slow rise after a
        // black stack shut off (the damper closed for the superheater, or the
        // exhaust gone), the valve sat at its least for 15 s and then rose half
        // a percent a second as the engineer opened up; the pressure fell
        // 4 bar, and a least fire under the full draft blew out (Wilfstor's
        // 2901, Discord, 2026-11-28).
        private const float CapWorkStep = 0.05f;
        private const float ClearRecover = 0.05f;

        // Held back by the cap this far under what he wants, working, a clear
        // stack is too little oil, not too much air: he does not close the
        // damper for it, and with a haze he opens the damper to burn more.
        private const float HeldBack = 0.02f;

        // The atomizer cracked at least this far with oil running: more
        // drummed on a small fire (2901 in game, 2026-10-10: 5 % open was 16
        // times the need on a standing fire). One of the cab wheel's 2.5 %
        // notches: 1 % rounded to shut on it.
        private const float LeastAtomizer = 0.025f;

        private const float AtomizedShare = 0.67f;

        // Blower: a little standing, more raising steam standing, wide to
        // clear the box with the fire out, near shut at the safety valve.
        private const float StandingBlower = 0.15f;
        private const float RaisingBlower = 0.6f;
        private const float WarmUpBlower = 0.25f;
        private const float ClearingBlower = 0.5f;
        private const float WarmUpValve = 0.28f;
        private const float SlowWarmUpValve = 0.12f;

 public const float SootToSand = 0.15f;
        public const float SootClear = 0.05f;
        public const float SandThrow = 0.7f;
        public const float SandEvery = 60f;

        /// <summary>
        /// He sands only working at least this hard, and at the hardest of
        /// the work he has lately heard (this share of it, its memory fading
        /// over this long, in s): sand scours with the square of the pull,
        /// so he throws while the engine draws its best (ICS pp. 54-55).
        /// </summary>
        public const float SandWork = 0.3f;
        public const float SandAtPeak = 0.9f;
        private const float SandPeakMemory = 300f;

        private float atomizerTrim;
        private float damper = 1f;
        private float blower = StandingBlower;
        private float sinceSand = SandEvery;
        private bool sanding;
        private float sandPeak;
        private float oilCap = 1f;
        private float sinceBlack = CapHold;
        // The work he heard when the cap was last set or let up.
        private float capWork;

        /// <summary>The firing valve he wants.</summary>
        public float Valve { get; private set; }

        /// <summary>Whether the cap he keeps for the smoke he has seen holds the valve under what the steam wants.</summary>
        public bool HeldBackBySmoke { get; private set; }

        /// <summary>The least valve he keeps lit, for the brick's heat.</summary>
        public float LeastFire { get; private set; } = LeastFireColdBrick;

        /// <summary>How the stack looks to him.</summary>
        public bool StackBlack { get; private set; }
        public bool StackClear { get; private set; }

        protected override void SnapshotFire(ref FiremanState s)
        {
            s.Oil = true;
            s.Valve = Valve;
            s.LeastFire = LeastFire;
            s.StackBlack = StackBlack;
            s.StackClear = StackClear;
        }

        protected override void MirrorFire(FiremanState s)
        {
            if (!s.Oil)
                return;
            Valve = s.Valve;
            LeastFire = s.LeastFire;
            StackBlack = s.StackBlack;
            StackClear = s.StackClear;
        }

        public FiremanActions Step(float dt, OilFire fire, FiremanReadings r)
        {
            if (fire == null)
                throw new ArgumentNullException(nameof(fire));
            var actions = new FiremanActions { Notices = Notices(fire, r) };
            if (Mode == FiremanMode.Off || !(dt > 0f))
                return actions;

            var j = Perceive(dt, r, fire.Parameters.Efficiency);
            Fire(dt, fire, r, j, ref actions);
            Air(dt, fire, r, j, ref actions);
            Water(dt, fire.FireOn, r, j, ref actions);
            Sand(dt, fire, r, ref actions);
            return actions;
        }

        private void Fire(float dt, OilFire fire, FiremanReadings r, Judgement j, ref FiremanActions actions)
        {
            var p = fire.Parameters;
            var lifting = r.Pressure >= r.SafetyValve - LiftMargin;
            StackBlack = fire.StackSmoke >= BlackSmoke;
            StackClear = fire.FireOn && fire.FeedRate > 0f && fire.StackSmoke < ClearSmoke;

            // The oil fire answers in seconds, so with the valve between its
            // stops the fire is as he set it, and the gauge tells him what it gives.
            var glow = Clamp((fire.BrickTemperature - OilFire.ColdBrick) / (OilFire.HotBrick - OilFire.ColdBrick), 0f, 1f);
            LeastFire = LeastFireColdBrick + (LeastFireHotBrick - LeastFireColdBrick) * glow;
            var settable = fire.FireOn && Valve > LeastFire && Valve < 1f;
            LearnFromGauge(dt, r, j, settable, lifting, StackBlack);

            var error = PressureTarget - r.Pressure;
            var want = RateFor(p, PlannedSteam * SteamHeat * Trim)
                       + OilPressureGain * p.MaxCombustionRate * (error > 0f ? error : j.Building ? 0f : 2f * error);
            // Never oil into a dead firebox: out, with the brick glowing hot
            // enough to relight it the oil catches again at once, but on dark
            // brick it would pool and flare back. With the tender's water gone
            // he lets the fire die.
            var alight = fire.FireOn || fire.BrickTemperature > OilFire.BrickRelights;
            sinceBlack = StackBlack ? 0f : sinceBlack + dt;
            // Black from too much oil, he cuts it. Black from overheated oil
            // sputtering is not: cutting for it took the valve to its least,
            // and the draft blew the fire out (audit 2026-11-09). He has the
            // heater shut by then, and waits for the oil to cool.
            var sputtering = fire.OilTemperature > OilFire.HotOil;
            if (StackBlack && !sputtering)
            {
                oilCap = Math.Max(LeastFire, Math.Min(oilCap, Valve) - BlackCut * dt);
                capWork = HeardDraw;
            }
            else
            {
                // The booster cut in is more oil wanted, as the engine's work is (#351).
                if (HeardDraw < capWork)
                    capWork = HeardDraw;
                else if (HeardDraw >= capWork + CapWorkStep)
                {
                    oilCap = Math.Min(1f, oilCap + HeardDraw - capWork);
                    capWork = HeardDraw;
                }
                if (StackClear)
                    oilCap = Math.Min(1f, oilCap + ClearRecover * dt);
                else if (sinceBlack >= CapHold)
                    oilCap = Math.Min(1f, oilCap + CapRecover * dt);
            }
            // The atomizer first: no more oil than its steam atomizes, and none
            // where that is under the least he keeps lit.
            var atomized = AtomizedShare * fire.AtomizableOil / Math.Max(1e-3f, fire.MaxFeed);
            var coldBoiler = r.ThermalShockEnabled && !j.Working && r.Work < WorkingShare && r.BoilerTemperature > 0f && r.BoilerTemperature < BoilerThermalShock.WarmTemperature;
            var warmingTooFast = r.ThermalShockEnabled && r.WarmingTooFast && !j.Working;
            var protectSuperheater = r.SuperheaterCareEnabled && r.SuperheaterHot && !j.Working && r.Throttle < Drifting.CrackedThrottle;
            var maxValve = protectSuperheater ? LeastFire
                : warmingTooFast ? Math.Max(LeastFire, SlowWarmUpValve)
                : coldBoiler ? Math.Max(LeastFire, WarmUpValve)
                : 1f;
            var wanted = Math.Min(want / Math.Max(1e-3f, fire.MaxFeed), maxValve);
            Valve = alight && r.TenderWater > 0f && r.TenderCoal > 0f && atomized >= LeastFire
                ? Clamp(Math.Min(Math.Min(wanted, oilCap), atomized), LeastFire, 1f)
                : 0f;
            HeldBackBySmoke = Valve > 0f && oilCap < Math.Min(1f, wanted) - HeldBack;
            actions.FiringValve = Valve;

            // The oil warm enough to run and burn clean, not so hot it sputters.
            actions.Heater = Clamp(HeaterHold + HeaterPerDegree * (OilGoal - fire.OilTemperature), 0f, 1f);

            // The atomizer matched to the oil (more for a hard exhaust and
            // cold oil), trimmed by the flame he sees.
            var cold = Clamp((OilFire.WarmOil - fire.OilTemperature) / (OilFire.WarmOil - OilFire.AmbientTemperature), 0f, 1f);
            var reckoned = AtomizingGoal * Math.Max(Valve, LeastFire) * (0.6f + 0.4f * Math.Min(1f, HeardWork)) * (1f + 1.5f * cold)
                           / OilFire.AtomizerCapacity;
            if (fire.FireOn && fire.FeedRate > 0f)
                atomizerTrim = Clamp(atomizerTrim + AtomizerTrimRate * (AtomizingGoal - fire.Atomizing) * dt,
                    -AtomizerTrimMost, AtomizerTrimMost);
            actions.Atomizer = Clamp(reckoned + atomizerTrim, LeastAtomizer, 1f);
        }

        // The damper and blower, worked toward a light haze at the stack.
        private void Air(float dt, OilFire fire, FiremanReadings r, Judgement j, ref FiremanActions actions)
        {
            if (!fire.FireOn)
            {
                // Out: the box cleared with the blower, ready for lighting.
                damper = 1f;
                blower = ClearingBlower;
            }
            else
            {
                var toward = StackBlack ? 1f : StackClear ? -1f : 0f;
                if (j.Working)
                {
                    // The oil held back for smoke: clear is too little oil, a
                    // haze is the air he must open to burn more.
                    if (HeldBackBySmoke)
                        toward = StackClear ? 0f : 1f;
                    damper = Clamp(damper + toward * AirStep * dt, LeastDamper, 1f);
                    // Black with the damper wide: the blower helps.
                    blower = StackBlack && damper >= 0.99f ? Clamp(blower + AirStep * dt, 0f, 0.5f) : Clamp(blower - AirStep * dt, 0f, 1f);
                }
                else
                {
                    var coldBoiler = r.ThermalShockEnabled && r.BoilerTemperature > 0f && r.BoilerTemperature < BoilerThermalShock.WarmTemperature;
                    var warmingTooFast = r.ThermalShockEnabled && r.WarmingTooFast;
                    var protectSuperheater = r.SuperheaterCareEnabled && r.SuperheaterHot && r.Throttle < Drifting.CrackedThrottle;
                    if (protectSuperheater)
                    {
                        blower = 0f;
                        damper = LeastDamper;
                    }
                    else
                    {
                        // Standing or drifting, the blower makes the draft.
                        blower = Clamp(blower + toward * AirStep * dt, 0f, 1f);
                        if (r.Standing && r.Pressure < PressureTarget - 1f)
                            blower = Math.Max(blower, coldBoiler ? WarmUpBlower : RaisingBlower);
                        if (warmingTooFast)
                            blower = Math.Min(blower, StandingBlower);
                        damper = Clamp(damper + toward * AirStep * dt, LeastDamper, 1f);
                    }
                }
            }
            actions.Damper = damper;
            actions.Blower = GlobeValve.BevelDisc.LiftForFlow(blower);
            actions.Door = 0f;
        }

        // Sooted flues sanded while working hard: black clouds at the stack as it scours.
        private void Sand(float dt, OilFire fire, FiremanReadings r, ref FiremanActions actions)
        {
            sinceSand += dt;
            sandPeak = Math.Max(HeardWork, sandPeak - sandPeak * Math.Min(1f, dt / SandPeakMemory));
            if (fire.FlueSoot >= SootToSand)
                sanding = true;
            else if (fire.FlueSoot < SootClear)
                sanding = false;
            if (!sanding || !fire.FireOn || HeardWork < SandWork || HeardWork < SandAtPeak * sandPeak || sinceSand < SandEvery)
                return;
            if (r.Sand < SandThrow)
                return;
            actions.Sand = SandThrow;
            sinceSand = 0f;
        }

        private static FiremanNotice Notices(OilFire fire, FiremanReadings r)
        {
            var notices = WaterNotices(r);
            if (r.TenderCoal <= 0f)
                notices |= FiremanNotice.TenderCoalOut;
            if (!fire.FireOn)
                notices |= FiremanNotice.FireOut;
            if (fire.OilTemperature < OilFire.WarmOil - 5f)
                notices |= FiremanNotice.ColdOil;
            if (fire.OilTemperature > OilFire.HotOil)
                notices |= FiremanNotice.HotOil;
            if (fire.FlueSoot >= SootToSand && r.Sand < SandThrow)
                notices |= FiremanNotice.NoSand;
            return notices;
        }
    }
}
