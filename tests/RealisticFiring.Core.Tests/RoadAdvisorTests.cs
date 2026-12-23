using System.Linq;
using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// The road ahead for a player firing by hand: a climb and its top said in
/// time by the automatic fireman's thresholds, steadily, and never before
/// anything the fire itself wants.
/// </summary>
public class RoadAdvisorTests
{
    private const float Speed = 10f, Mass = 600_000f, Every = 2f;
    private const float FireLead = 900f, WaterLead = 3000f, Stretch = 200f;

    // A road by its height at each distance along the line, and a train run over it, read every 2 s.
    private sealed class Run
    {
        private readonly Func<float, float> height;
        private readonly RoadReckoner reckoner = new RoadReckoner(2.5e6f);
        private readonly float end;

        public Run(Func<float, float> height, float end = 20_000f)
        {
            this.height = height;
            this.end = end;
        }

        public RoadAdvisor Advisor { get; } = new RoadAdvisor();
        public float At { get; private set; }
        public float Glass = 0.5f;
        public Func<float> Shake = () => 0f;

        public float GradeHere => (height(At + 150f) - height(At)) / 150f;

        /// <summary>Working just as the grade under it needs, or <paramref name="work"/>.</summary>
        public string? Read(float? work = null)
        {
            var road = Enumerable.Range(0, (int)((WaterLead + Stretch) / 20f) + 1).Select(i => i * 20f)
                .Where(d => At + d <= end).Select(d => new RoadPoint(d, height(At + d))).ToList();
            Advisor.Read(new RoadReading
            {
                Road = road, Reckoner = reckoner, Mass = Mass, Speed = Speed, GradeNow = GradeHere,
                Work = (work ?? Math.Max(0f, reckoner.WorkPerWatt * RoadReckoner.Pull(Mass, Speed, GradeHere))) + Shake(),
                FireLead = FireLead, WaterLead = WaterLead, Stretch = Stretch, Glass = Glass, Elapsed = Every,
            });
            At += Speed * Every;
            return Advisor.Say()?.Text;
        }

        public string? To(float at)
        {
            var said = Advisor.Say()?.Text;
            while (At < at)
                said = Read();
            return said;
        }
    }

    // Level to 5 km, then this grade for so long, then level.
    private static Func<float, float> Hill(float grade, float length) => d => grade * Math.Clamp(d - 5000f, 0f, length);

    [Fact]
    public void AClimbIsSaidForTheWaterFirstThenForTheFire()
    {
        var run = new Run(Hill(0.03f, 3000f));
        Assert.Null(run.To(1500f));
        Assert.Equal("Climb in 2.5 km as the switches are set: fill the boiler.", run.To(2520f));
        Assert.Equal("Climb in 800 m as the switches are set: build the fire and fill the boiler.", run.To(4220f));
        // On it, there is nothing ahead to make ready for.
        Assert.Null(run.To(5200f));
    }

    [Fact]
    public void WithTheGlassHighOnlyTheFireIsAskedFor()
    {
        var run = new Run(Hill(0.03f, 3000f)) { Glass = 0.8f };
        Assert.Null(run.To(3000f));
        Assert.EndsWith(": build the fire.", run.To(4300f));
    }

    [Fact]
    public void TheGlassAtItsMarkDoesNotFlickerTheLine()
    {
        var run = new Run(Hill(0.03f, 3000f)) { Glass = 0.6f };
        run.To(2600f);
        for (var i = 0; i < 20; i++)
        {
            run.Glass = i % 2 == 0 ? 0.71f : 0.74f;
            Assert.EndsWith("fill the boiler.", run.Read());
        }
        run.Glass = 0.76f;
        Assert.Null(run.Read());
        run.Glass = 0.72f;
        Assert.Null(run.Read());
    }

    [Fact]
    public void TheTopIsSaidOnceTheFiremanWouldEaseForIt()
    {
        var run = new Run(Hill(0.03f, 3000f));
        // Too far off yet: he fires for the climb.
        Assert.Null(run.To(7300f));
        var said = run.To(7620f);
        Assert.Equal("Top of the climb in 400 m: ease the firing.", said);
        Assert.Null(run.To(8200f));
    }

    [Fact]
    public void AShortEaseInAClimbIsNotItsTop()
    {
        // 300 m level in the middle of it.
        var run = new Run(d => 0.03f * (Math.Clamp(d - 5000f, 0f, 1000f) + Math.Clamp(d - 6300f, 0f, 2000f)));
        run.To(5200f);
        while (run.At < 6000f)
            Assert.DoesNotContain("Top", run.Read() ?? "");
    }

    [Fact]
    public void AnEasyGradeOrTheLevelAfterADescentIsNoClimb()
    {
        var easy = new Run(Hill(0.004f, 3000f));
        while (easy.At < 5000f)
            Assert.Null(easy.Read());
        // Drifting down 3 % with steam off: the level at its foot takes little.
        var down = new Run(d => -0.03f * Math.Min(d, 3000f));
        while (down.At < 3500f)
            Assert.Null(down.Read(work: 0f));
    }

    [Fact]
    public void ItHoldsThroughAnUnsteadyExhaustAndCountsDown()
    {
        var beat = 0;
        // A grade a hair over the threshold, the work heard swinging about it.
        var run = new Run(Hill(0.0195f, 3000f)) { Shake = () => ++beat % 3 == 0 ? -0.02f : 0.05f };
        var changes = 0;
        var last = run.To(2000f);
        var distance = float.MaxValue;
        while (run.At < 4800f)
        {
            var said = run.Read();
            if ((said == null) != (last == null))
                changes++;
            last = said;
            if (said == null)
                continue;
            var words = said.Split(' ');
            var now = float.Parse(words[2], System.Globalization.CultureInfo.InvariantCulture) * (words[3] == "km" ? 1000f : 1f);
            Assert.True(now <= distance, $"{said} after {distance}");
            distance = now;
        }
        Assert.InRange(changes, 0, 1);
        Assert.NotNull(last);
    }

    [Fact]
    public void OneOddReadingChangesNothing()
    {
        var run = new Run(Hill(0.03f, 3000f));
        var said = run.To(4400f);
        Assert.NotNull(said);
        run.Advisor.Read(new RoadReading
        {
            Road = new[] { new RoadPoint(0f, 0f), new RoadPoint(4000f, 0f) }, Reckoner = new RoadReckoner(2.5e6f), Mass = Mass, Speed = Speed,
            FireLead = FireLead, WaterLead = WaterLead, Stretch = Stretch, Glass = 0.5f, Elapsed = 0f,
        });
        Assert.Equal(said, run.Advisor.Say()?.Text);
    }

    [Fact]
    public void OffTheRoadOrStoppedNothingIsSaid()
    {
        var run = new Run(Hill(0.03f, 3000f));
        Assert.NotNull(run.To(4400f));
        run.Advisor.Read(new RoadReading { Road = Array.Empty<RoadPoint>(), Reckoner = new RoadReckoner(1e6f), GradeNow = float.NaN });
        Assert.Null(run.Advisor.Say());
        run.To(4460f);
        run.Advisor.Reset();
        Assert.Null(run.Advisor.Say());
    }

    [Fact]
    public void AClimbPastTheRoadsEndIsNotGuessedAt()
    {
        var run = new Run(Hill(0.03f, 3000f), end: 5100f);
        while (run.At < 4800f)
            Assert.Null(run.Read());
    }

    [Theory]
    [InlineData(AdviceLevel.Act)]
    [InlineData(AdviceLevel.Watch)]
    public void AnythingTheFireWantsComesFirst(AdviceLevel level)
    {
        var road = new Advice(AdviceLevel.Watch, "Climb");
        Assert.Equal("Fire", FiringAdvice.ThenRoad(new Advice(level, "Fire"), road).Text);
        Assert.Equal("Climb", FiringAdvice.ThenRoad(new Advice(AdviceLevel.Ok, "Steady"), road).Text);
        Assert.Equal("Steady", FiringAdvice.ThenRoad(new Advice(AdviceLevel.Ok, "Steady"), null).Text);
    }

    [Fact]
    public void DistancesReadAsAPlaceAhead()
    {
        var metric = default(DisplayUnits);
        Assert.Equal("100 m", metric.RoadDistance(20f));
        Assert.Equal("400 m", metric.RoadDistance(430f));
        Assert.Equal("1.0 km", metric.RoadDistance(960f));
        Assert.Equal("2.4 km", metric.RoadDistance(2400f));
#if !PUBLIC_RELEASE
        var imperial = new DisplayUnits(UnitMode.Imperial);
        Assert.Equal("0.1 mi", imperial.RoadDistance(20f));
        Assert.Equal("0.6 mi", imperial.RoadDistance(900f));
#endif
    }
}
