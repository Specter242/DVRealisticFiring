using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

 public class LiveConversionTests
{
    private static LiveConversionVerdict Decide(LiveConversionFacts facts) => LiveConversion.Decide(facts, out _);

    [Fact]
    public void A_standing_engine_with_nobody_aboard_converts_now()
    {
        Assert.Equal(LiveConversionVerdict.Now, LiveConversion.Decide(new LiveConversionFacts { Speed = 0.02f }, out var why));
        Assert.Null(why);
    }

    [Theory]
    [InlineData(0.1f)]
    [InlineData(-0.5f)]
    [InlineData(15f)]
    [InlineData(float.NaN)]
    public void A_moving_engine_waits(float speed)
    {
        Assert.Equal(LiveConversionVerdict.WhenSafe, LiveConversion.Decide(new LiveConversionFacts { Speed = speed }, out var why));
        Assert.Equal("it is moving", why);
    }

    // #204: a guest left in the host's world as the session ended (its own settings back) rebuilt the host's S282s.
    [Fact]
    public void The_hosts_engines_are_never_rebuilt_in_a_world_joined_as_a_guest()
    {
        Assert.Equal(LiveConversionVerdict.NextLoad, LiveConversion.Decide(new LiveConversionFacts { HostsWorld = true }, out var why));
        Assert.Equal("it is the host's engine, in the world of a multiplayer session", why);
        // Even standing, with nobody aboard and the session over.
        Assert.Equal(LiveConversionVerdict.NextLoad, Decide(new LiveConversionFacts { HostsWorld = true, Speed = 0f, MultiplayerSession = false }));
    }

    [Fact]
    public void Aboard_driven_held_or_derailed_waits_until_safe()
    {
        Assert.Equal(LiveConversionVerdict.WhenSafe, Decide(new LiveConversionFacts { PlayerAboard = true }));
        Assert.Equal(LiveConversionVerdict.WhenSafe, Decide(new LiveConversionFacts { AiEngineer = true }));
        Assert.Equal(LiveConversionVerdict.WhenSafe, Decide(new LiveConversionFacts { HeldFromDeletion = true }));
        Assert.Equal(LiveConversionVerdict.WhenSafe, Decide(new LiveConversionFacts { Derailed = true }));
        Assert.Equal(LiveConversionVerdict.WhenSafe, Decide(new LiveConversionFacts { TrackUnknown = true }));
    }

    [Fact]
    public void Aboard_is_told_before_moving_so_a_drifting_engine_keeps_one_reason()
    {
        LiveConversion.Decide(new LiveConversionFacts { PlayerAboard = true, Speed = 1.2f }, out var why);
        Assert.Equal("you are aboard", why);
        LiveConversion.Decide(new LiveConversionFacts { AiEngineer = true, Speed = 8f }, out why);
        Assert.Equal("an AI engineer has it", why);
    }

    [Fact]
    public void A_waiting_engine_is_told_again_only_for_a_new_verdict_or_a_lasting_new_reason()
    {
        const LiveConversionVerdict wait = LiveConversionVerdict.WhenSafe;
        Assert.True(LiveConversion.Retell(false, wait, null, 0f, wait, "it is moving", 5f));
        Assert.False(LiveConversion.Retell(true, wait, "it is moving", 0f, wait, "it is moving", 500f));
        Assert.False(LiveConversion.Retell(true, wait, "it is moving", 100f, wait, "you are aboard", 130f));
        Assert.True(LiveConversion.Retell(true, wait, "it is moving", 100f, wait, "you are aboard", 160f));
        Assert.True(LiveConversion.Retell(true, wait, "it is moving", 100f, LiveConversionVerdict.NextLoad, "in a multiplayer session", 101f));
    }

    [Fact]
    public void Multiplayer_identity_gadgets_and_restoration_wait_for_the_next_load()
    {
        Assert.Equal(LiveConversionVerdict.NextLoad, Decide(new LiveConversionFacts { MultiplayerSession = true }));
        Assert.Equal(LiveConversionVerdict.NextLoad, Decide(new LiveConversionFacts { NoIdentity = true }));
        Assert.Equal(LiveConversionVerdict.NextLoad, Decide(new LiveConversionFacts { GadgetsFitted = true }));
        Assert.Equal(LiveConversionVerdict.NextLoad, Decide(new LiveConversionFacts { InRestoration = true }));
    }

    [Fact]
    public void The_next_load_outranks_waiting()
    {
        // A moving engine in a multiplayer session would never convert live, so the player is told the next load.
        var facts = new LiveConversionFacts { MultiplayerSession = true, Speed = 20f, PlayerAboard = true };
        Assert.Equal(LiveConversionVerdict.NextLoad, LiveConversion.Decide(facts, out var why));
        Assert.Equal("in a multiplayer session", why);
    }

    [Fact]
    public void The_notice_says_what_happens_and_when()
    {
        Assert.Equal("L-071 is out of the shops, burning oil.", LiveConversion.Notice("L-071", true, LiveConversionVerdict.Now, null));
        Assert.Contains("once it can (it is moving)", LiveConversion.Notice("L-071", true, LiveConversionVerdict.WhenSafe, "it is moving"));
        Assert.EndsWith("burning coal again when the game next loads (in a multiplayer session).",
            LiveConversion.Notice("L-071", false, LiveConversionVerdict.NextLoad, "in a multiplayer session"));
    }

    [Fact]
    public void A_refit_notice_names_the_part()
    {
        Assert.Equal("L-071 is out of the shops, with its stoker fitted.",
            LiveConversion.Notice("L-071", "with its stoker fitted", LiveConversionVerdict.Now, null));
        Assert.EndsWith("It comes out with its booster fitted.",
            LiveConversion.Notice("L-071", "with its booster fitted", LiveConversionVerdict.WhenSafe, "you are aboard"));
    }
}
