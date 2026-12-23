using System;

namespace RealisticFiring.Core
{
    /// <summary>The watchman's hands, for one stretch of a layover. All pressures absolute.</summary>
    public sealed class EngineWatch
    {
        public bool RaiseSteam;
        public Func<float, float> TakeCoal;
        public Func<float, float> FeedWater;
        public Func<float, StandingDraft> Shut;
        public Func<float, StandingDraft> Open;
        public float ShopPressure;

        public bool Banked { get; private set; }
        public bool OutOfCoal { get; private set; }
        public float Added { get; private set; }
        public float Fed { get; private set; }
        public bool Drawing { get; private set; }
        public float Valve { get; private set; }
        public float Atomizer { get; private set; }
        public float Heater { get; private set; }
        private bool cleaned;

        // Fill in lots. Allow for the swell on heating, as well as the grade
        // and the shrinkage that can bare a sheet on a cold engine.
        internal void Feed(IStandingBoiler boiler, StandingConditions left)
        {
            if (FeedWater == null || !(boiler.Mass > 0f))
                return;
            var hot = boiler.LevelAt(left.SafetyValve);
            var cover = Math.Min(Cover(hot, left) - LowWaterAlarm.Margin, Cover(boiler.Level, left) - StandingEngine.LeastCover);
            var want = RaiseSteam ? 0.095f : 0.055f;
            if (cover >= want - 0.04f || !(hot > 0f && hot < 0.91f))
                return;
            var fed = FeedWater(boiler.Mass * Math.Min(0.91f - hot, want - cover) / hot);
            if (fed > 0f)
            {
                Fed += fed;
                boiler.Settle();
            }
        }

        private static float Cover(float level, StandingConditions left) =>
            (left.OverCrown?.Invoke(level) ?? level) - left.CrownSheet;

        internal void Tend(FireModel fire, float pressure, float lift, float left, float rate)
        {
            var box = fire.Parameters.MaxCoalCapacity;
            if (RaiseSteam)
            {
                Drawing = pressure < lift - 0.8f;
                if (!cleaned || fire.AshMass + fire.ClinkerMass > 0.08f * box)
                {
                    fire.DressFire();
                    cleaned = true;
                }
                if (fire.CoalMass < box * 0.48f)
                    fire.AddCoalEvenly(Draw(fire, box * 0.58f));
                if (!fire.FireOn && fire.CoalMass > 0f)
                    fire.Ignite();
                return;
            }
            // Let the settled rate tell us whether the fire needs touching.
            // A thin tail burns slowly. Leave a hand bank alone until it
            // actually needs covering.
            if (!Banked && rate * left > fire.CoalMass && (left > 900f || fire.CoalMass < box * 0.12f))
            {
                var back = fire.Zones[0].Coal + fire.Zones[1].Coal + fire.Zones[2].Coal;
                if (back < 0.85f * fire.CoalMass || fire.CoalMass < box * 0.12f)
                {
                    for (var pass = 0; pass < 2; pass++)
                        for (var i = GrateLayout.ZoneCount - 1; i >= GrateLayout.Columns; i--)
                            fire.Push((GrateZone)i, GrateDirection.Back);
                    Banked = true;
                }
            }
            if (Banked && fire.CoalMass < box * 0.12f && !OutOfCoal)
            {
                var coal = Draw(fire, box * 0.25f);
                for (var i = 0; i < GrateLayout.Columns; i++)
                    fire.AddCoal(coal / GrateLayout.Columns, (GrateZone)i);
            }
        }

        private float Draw(FireModel fire, float target)
        {
            var wanted = Math.Min(target, fire.Parameters.MaxCoalCapacity - fire.StarterMass) - fire.CoalMass;
            if (!(wanted > 0f)) return 0f;
            var taken = TakeCoal?.Invoke(wanted) ?? 0f;
            OutOfCoal = taken <= 0f;
            Added += taken;
            return taken;
        }

        // Light a little before the atomizer or the heating coil would
        // lose its steam. On a cold start only the paid crew has shop steam.
        internal StandingDraft Burner(OilFire fire, ref OilFireInputs inputs, float lift)
        {
            var pressure = inputs.BoilerPressure;
            var target = RaiseSteam ? lift - 0.65f : Math.Min(5f, lift - 1f);
            Drawing = pressure < target && inputs.TenderFuel > 0f;
            if (RaiseSteam)
                inputs.SteamLinePressure = ShopPressure;
            var draft = Drawing ? Open(pressure) : Shut(pressure);
            Heater = inputs.Heater = fire.OilTemperature < OilFire.WarmOil + 3f && inputs.TenderFuel > 0f ? 1f : 0f;
            var share = OilFire.SteamValveShare(Math.Max(pressure, inputs.SteamLinePressure));
            Valve = inputs.FiringValve = Drawing && fire.OilTemperature >= OilFire.WarmOil && share > 0f
                ? Math.Min(share, draft.Air / (FireModel.AirPerCoal * fire.MaxFeed)) : 0f;
            Atomizer = inputs.Atomizer = share > 0f ? Math.Min(1f, 0.5f * Valve / share) : 0f;
            if (Valve > 0f && !fire.FireOn && fire.PooledOil + fire.Vapor > OilFire.SafeToLight)
                Valve = inputs.FiringValve = 0f;
            if (Valve > 0f && !fire.FireOn)
                fire.Ignite();
            return draft;
        }
    }

    public sealed partial class FireModel
    {
        // The shed crew clean the bars and spread the existing bed. Neither
        // light-up nor leveling is a reason to replace the coal with a new load.
        internal void DressFire()
        {
            var fresh = FreshMass / GrateLayout.ZoneCount;
            var burning = BurningMass / GrateLayout.ZoneCount;
            foreach (var zone in zones)
            {
                zone.Fresh = fresh;
                zone.Burning = burning;
                zone.Ash = zone.Clinker = 0f;
            }
            Ashpan = 0f;
        }
    }
}
