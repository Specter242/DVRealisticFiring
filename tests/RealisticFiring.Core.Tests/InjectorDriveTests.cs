using System;
using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// Another mod's hand on an injector through <see cref="InjectorDrive"/>
/// (tracker #333: with Realistic Coal Fireboxes off there is no fireman, and
/// AI Engineer opened only the water valve, so a two-valve injector never fed).
/// </summary>
public class InjectorDriveTests
{
    private const float Dt = 0.05f;
    private const float WaterPace = 1.2f;
    private const float SteamPace = 3f;

    private sealed class Steam : ISteamProperties
    {
        public float SteamEnthalpy(float pressure) => 2675f + 9f * (pressure - 1f);
        public float WaterEnthalpy(float temperature) => 4.19f * temperature;
        public float WaterTemperature(float enthalpy) => enthalpy / 4.19f;
        public float SaturationTemperature(float pressure) => 100f + 8f * (pressure - 1f);
    }

    private static readonly Steam Water = new Steam();

    private sealed class Cab
    {
        public readonly Injector Injector;
        public readonly bool TwoValves;
        public float Lever;
        public float SteamValve;
        public InjectorFlow Flow;
        public bool SteamShutBeforeWater = true;

        public Cab(Injector injector, bool twoValves)
        {
            Injector = injector;
            TwoValves = twoValves;
        }

        public void Run(bool on, float feed, float seconds, float pressure = 14f)
        {
            for (var t = 0f; t < seconds - 1e-4f; t += Dt)
            {
                var (water, steam) = InjectorDrive.Step(on, feed, Injector.State, Lever, TwoValves, SteamValve, 0f,
                    pressure, Injector.Spec.StartPressure, 10_000f, Injector.Spec.CrackOpening);
                Lever = Toward(Lever, water, WaterPace);
                SteamValve = Toward(SteamValve, steam, SteamPace);
                if (TwoValves && Lever <= InjectorSpec.OpenThreshold && SteamValve >= InjectorSpec.SteamPrimeFrom)
                    SteamShutBeforeWater = false;
                Flow = Injector.Step(Dt, new InjectorInputs
                {
                    SteamValve = TwoValves ? SteamValve : Lever,
                    WaterValve = TwoValves ? Lever : (float?)null,
                    BoilerPressure = pressure,
                    TenderWater = 10_000f,
                    BoilerSpace = 5_000f,
                    TenderWaterTemperature = 15f,
                }, Water);
            }
        }

        private static float Toward(float from, float to, float pace) =>
            from + Math.Max(-pace * Dt, Math.Min(pace * Dt, to - from));
    }

    private static Injector NonLifter() => new Injector(new InjectorSpec(4.6f, 15f));

    private static Injector Lifter() => new Injector(new InjectorSpec(4f, 15f) { Lifting = true });

    [Fact]
    public void TheWaterValveAloneNeverFeeds()
    {
        var injector = NonLifter();
        var flow = default(InjectorFlow);
        for (var t = 0f; t < 20f; t += Dt)
            flow = injector.Step(Dt, new InjectorInputs
            {
                SteamValve = 0f,
                WaterValve = 1f,
                BoilerPressure = 14f,
                TenderWater = 10_000f,
                BoilerSpace = 5_000f,
                TenderWaterTemperature = 15f,
            }, Water);

        Assert.NotEqual(InjectorState.Working, flow.State);
        Assert.Equal(0f, flow.WaterIn);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATwoValveInjectorIsStartedAndFeeds(bool lifting)
    {
        var cab = new Cab(lifting ? Lifter() : NonLifter(), twoValves: true);

        cab.Run(on: true, feed: 1f, seconds: 20f);

        Assert.Equal(InjectorState.Working, cab.Flow.State);
        Assert.True(cab.Flow.WaterIn > 0f);
        Assert.Equal(1f, cab.SteamValve, 3);
        Assert.Equal(1f, cab.Lever, 3);
    }

    [Fact]
    public void AOneLeverInjectorIsStartedAndFeeds()
    {
        var cab = new Cab(NonLifter(), twoValves: false);

        cab.Run(on: true, feed: 1f, seconds: 20f);

        Assert.Equal(InjectorState.Working, cab.Flow.State);
        Assert.True(cab.Flow.WaterIn > 0f);
    }

    [Fact]
    public void AFeedBelowFullIsRegulatedOnTheWaterValve()
    {
        var cab = new Cab(NonLifter(), twoValves: true);

        cab.Run(on: true, feed: 0.4f, seconds: 20f);

        Assert.Equal(InjectorState.Working, cab.Flow.State);
        Assert.Equal(0.4f, cab.Lever, 3);
        Assert.Equal(1f, cab.SteamValve, 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoppingShutsItAndTheSteamGoesBeforeTheWater(bool twoValves)
    {
        var cab = new Cab(NonLifter(), twoValves);
        cab.Run(on: true, feed: 1f, seconds: 20f);
        Assert.Equal(InjectorState.Working, cab.Flow.State);

        cab.Run(on: false, feed: 0f, seconds: 5f);

        Assert.Equal(0f, cab.Lever, 3);
        Assert.Equal(0f, cab.SteamValve, 3);
        Assert.Equal(0f, cab.Flow.WaterIn);
        Assert.True(cab.SteamShutBeforeWater);
    }

    [Fact]
    public void ItWaitsForPressureBeforeStarting()
    {
        var cab = new Cab(NonLifter(), twoValves: true);

        cab.Run(on: true, feed: 1f, seconds: 5f, pressure: 2f);

        Assert.Equal(0f, cab.SteamValve, 3);
        Assert.NotEqual(InjectorState.Working, cab.Flow.State);
    }

    [Fact]
    public void AFixedLifterIsPrimedOnItsNotchThenFedWideOpen()
    {
        var injector = Lifter();
        var lever = 0f;
        var flow = default(InjectorFlow);
        var primedAt = float.NaN;
        for (var t = 0f; t < 20f; t += Dt)
        {
            var (water, steam) = InjectorDrive.Step(true, 0.4f, injector.State, lever, false, 0f, 0f,
                14f, injector.Spec.StartPressure, 10_000f, injector.Spec.CrackOpening, fixedWater: true);
            Assert.Equal(0f, steam);
            if (injector.State != InjectorState.Working && float.IsNaN(primedAt))
                Assert.Equal(InjectorSpec.SteamPrime, water, 3);
            lever = water;
            flow = injector.Step(Dt, new InjectorInputs
            {
                SteamValve = lever,
                WaterValve = 1f,
                BoilerPressure = 14f,
                TenderWater = 10_000f,
                BoilerSpace = 5_000f,
                TenderWaterTemperature = 15f,
            }, Water);
            if (flow.State == InjectorState.Working && float.IsNaN(primedAt))
                primedAt = t;
        }

        Assert.Equal(InjectorState.Working, flow.State);
        Assert.Equal(1f, lever, 3);
        Assert.True(flow.WaterIn > 0f);
    }
}
