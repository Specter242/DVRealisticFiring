using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

public class PlumeSurgeTests
{
    [Fact]
    public void SurgeWavePropagatesUpwardSlowsAndRetires()
    {
        var wave = PlumeSurge.Begin(20f, 1f);
        Assert.Equal(0f, wave.Height, 3);
        Assert.Equal(1f, wave.Alive, 3);

        PlumeSurge.Step(ref wave, 0.1f);
        var h1 = wave.Height;
        Assert.InRange(h1, 1.5f, 2.2f);
        Assert.True(wave.Alive < 1f && wave.Alive > 0.5f);

        PlumeSurge.Step(ref wave, 0.1f);
        var dh2 = wave.Height - h1;
        Assert.True(dh2 < h1, "wave crest slows as the jet widens");

        for (var i = 0; i < 40; i++)
            PlumeSurge.Step(ref wave, 0.1f);
        Assert.Equal(0f, wave.Alive, 3);
    }

    [Fact]
    public void CenterSurgesStrongestWhileShouldersBulgeOutward()
    {
        var wave = PlumeSurge.Begin(20f, 1f, initialAge: 0.12f);
        PlumeSurge.Sample(wave, wave.Height, 0f, 0.58f, out var centerUp, out var centerBulge);
        PlumeSurge.Sample(wave, wave.Height, 0.45f, 0.58f, out var midUp, out var midBulge);
        PlumeSurge.Sample(wave, wave.Height, 0.9f, 0.58f, out var edgeUp, out var edgeBulge);

        Assert.True(centerUp > midUp && midUp > edgeUp, $"expected smooth radial falloff: {centerUp}, {midUp}, {edgeUp}");
        Assert.True(centerUp > 3f * edgeUp);
        Assert.Equal(0f, centerBulge, 3);
        Assert.True(edgeBulge > 0f && midBulge > 0f, "shoulders push outward at crest");

        PlumeSurge.Sample(wave, wave.Height - 1.0f, 0.8f, 0.58f, out _, out var wakeBulge);
        Assert.True(wakeBulge <= 0f, "wake behind crest entrains gently inward");
    }

    [Fact]
    public void PipeSpeedIsSmoothParabolicFromCenterToWall()
    {
        Assert.Equal(24f, PlumeSurge.PipeSpeed(0f, 24f, 6f), 3);
        Assert.Equal(6f, PlumeSurge.PipeSpeed(1f, 24f, 6f), 3);
        Assert.Equal(19.5f, PlumeSurge.PipeSpeed(0.5f, 24f, 6f), 3);
    }
}
