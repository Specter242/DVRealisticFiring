using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// Fleet-wide vs per-locomotive career upgrade resolution, prerequisites,
/// multi-locomotive independence, save migration, and the kiosk's owned-locomotive list.
/// </summary>
public class UpgradeLedgerTests
{
    private const string LocoA = "11111111-1111-1111-1111-111111111111";
    private const string LocoB = "22222222-2222-2222-2222-222222222222";
    private const string LocoC = "33333333-3333-3333-3333-333333333333";

    [Fact]
    public void TankEngineConversionIsIndependentAndReversible()
    {
        const UpgradeMask tank = UpgradeMask.S060OilBurner;
        Assert.Contains((tank, "s060OilBurner"), UpgradeKeys.All);
        Assert.True(UpgradeKeys.Allows("LocoS060", tank));
        Assert.False(UpgradeKeys.Allows("LocoS282A", tank));
        var ledger = new UpgradeLedger();
        Assert.False(ledger.IsFitted(tank, UpgradeRulesSet.Default, UpgradeScope.FleetWide, false, LocoA));
        Assert.True(ledger.Buy(tank | UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsFitted(tank, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, true, LocoA));
        Assert.False(ledger.IsFitted(tank, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, true, LocoB));
        Assert.True(ledger.Revert(tank, UpgradeScope.PerLocomotive, LocoA));
        Assert.Equal(UpgradeMask.BrickArch, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, true, LocoA));
    }

    [Fact]
    public void SpeedometerFitsBothStockEnginesAndFollowsPurchaseScope()
    {
        const UpgradeMask gauge = UpgradeMask.Speedometer;
        Assert.Contains((gauge, "speedometer"), UpgradeKeys.All);
        Assert.True(UpgradeKeys.Allows("LocoS060", gauge));
        Assert.True(UpgradeKeys.Allows("LocoS282A", gauge));
        Assert.False(UpgradeKeys.Allows("LocoS282B", gauge));
        var ledger = new UpgradeLedger();
        var rules = UpgradeRulesSet.Default;
        Assert.True(ledger.IsFitted(gauge, rules, UpgradeScope.FleetWide, inCareer: false, LocoA));
        Assert.False(ledger.IsFitted(gauge, rules, UpgradeScope.FleetWide, inCareer: true, LocoA));
        Assert.True(ledger.Buy(gauge, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsFitted(gauge, rules, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(gauge, rules, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        Assert.True(ledger.Buy(gauge, UpgradeScope.FleetWide, LocoA));
        Assert.True(ledger.IsFitted(gauge, rules, UpgradeScope.FleetWide, inCareer: true, LocoB));
    }

    [Fact]
    public void FreshCareerHasNothingFittedInEitherScopeAndSandboxHasEverything()
    {
        var ledger = new UpgradeLedger();
        Assert.False(ledger.HasAnyBought);
        Assert.Equal(UpgradeMask.None, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoA));
        Assert.Equal(UpgradeMask.None, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        // Sandbox: every improvement, and the engine as it came (no oil conversion).
        Assert.Equal(UpgradeMask.All & ~UpgradeKeys.Alternatives, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: false, LocoA));
        Assert.Equal(UpgradeMask.All & ~UpgradeKeys.Alternatives, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: false, LocoA));
    }

    [Fact]
    public void TwoPersonCabIsAnS282AlternativeBoughtAndTakenBackOnItsOwn()
    {
        var ledger = new UpgradeLedger();
        Assert.Equal(1 << 10, (int)UpgradeMask.S282TwoPersonCab);
        Assert.Equal("s282TwoPerson", UpgradeKeys.S282TwoPersonCab);
        Assert.Contains((UpgradeMask.S282TwoPersonCab, "s282TwoPerson"), UpgradeKeys.All);
        Assert.True(UpgradeKeys.Allows("LocoS282A", UpgradeMask.S282TwoPersonCab));
        Assert.False(UpgradeKeys.Allows("LocoS060", UpgradeMask.S282TwoPersonCab));
        // Sandbox keeps the cab as it came; a career fits it once bought, and only on the engine bought for.
        Assert.False(ledger.IsFitted(UpgradeMask.S282TwoPersonCab, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: false, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282TwoPersonCab | UpgradeMask.S282Stoker, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsFitted(UpgradeMask.S282TwoPersonCab, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282TwoPersonCab, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        // Taken back, the stoker bought with it stays.
        Assert.True(ledger.CanRevert(UpgradeMask.S282TwoPersonCab, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.True(ledger.Revert(UpgradeMask.S282TwoPersonCab, UpgradeScope.PerLocomotive, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282TwoPersonCab, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.True(ledger.IsFitted(UpgradeMask.S282Stoker, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        // Always fitted lays out every S282 so, sandbox included.
        var always = new UpgradeRulesSet(FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            s282TwoPersonCab: FittingRule.AlwaysFitted);
        Assert.True(ledger.IsFitted(UpgradeMask.S282TwoPersonCab, always, UpgradeScope.FleetWide, inCareer: false, LocoB));
        Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, always, UpgradeScope.FleetWide, inCareer: false, LocoB));
    }

    [Fact]
    public void SecondAirPumpIsAnS282ImprovementBoughtPerLocomotiveAndCarriedInTheHostsMask()
    {
        var ledger = new UpgradeLedger();
        Assert.Equal(1 << 11, (int)UpgradeMask.S282SecondAirPump);
        Assert.Equal("s282SecondAirPump", UpgradeKeys.S282SecondAirPump);
        Assert.Contains((UpgradeMask.S282SecondAirPump, "s282SecondAirPump"), UpgradeKeys.All);
        Assert.Equal(UpgradeKeys.All.Length, UpgradeKeys.All.Select(e => e.Key).Distinct().Count());
        Assert.True((UpgradeMask.All & UpgradeMask.S282SecondAirPump) != 0);
        Assert.True(UpgradeKeys.Allows("LocoS282A", UpgradeMask.S282SecondAirPump));
        Assert.False(UpgradeKeys.Allows("LocoS060", UpgradeMask.S282SecondAirPump));
        // An improvement, not an alternative: sandbox has it, a career once bought, and it is not taken back.
        Assert.Equal(UpgradeMask.None, UpgradeKeys.Alternatives & UpgradeMask.S282SecondAirPump);
        Assert.True(ledger.IsFitted(UpgradeMask.S282SecondAirPump, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: false, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282SecondAirPump, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282SecondAirPump, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsFitted(UpgradeMask.S282SecondAirPump, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282SecondAirPump, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        Assert.False(ledger.IsFitted(UpgradeMask.S282SecondAirPump, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoA));
        Assert.False(ledger.CanRevert(UpgradeMask.S282SecondAirPump, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.Revert(UpgradeMask.S282SecondAirPump, UpgradeScope.PerLocomotive, LocoA));
        // Never fitted takes it off the engine bought for; Always fitted puts it on every S282.
        var never = new UpgradeRulesSet(FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            s282SecondAirPump: FittingRule.NeverFitted);
        Assert.Equal(FittingRule.NeverFitted, never.RuleFor(UpgradeMask.S282SecondAirPump));
        Assert.False(ledger.IsFitted(UpgradeMask.S282SecondAirPump, never, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        var always = new UpgradeRulesSet(FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            s282SecondAirPump: FittingRule.AlwaysFitted);
        Assert.True(ledger.IsFitted(UpgradeMask.S282SecondAirPump, always, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        // Bit 11 survives the host's per-locomotive masks on the wire.
        var sent = new[] { new HostLocomotive(Coal, UpgradeMask.S282SecondAirPump | UpgradeMask.S282TwoPersonCab, builtOil: false) };
        Assert.Equal(sent, Read(Written(sent)));
    }

    [Fact]
    public void OilConversionIsAnAlternativeLeftOffInSandboxUntilBoughtOrAlwaysFitted()
    {
        var ledger = new UpgradeLedger();
        Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: false, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        var always = new UpgradeRulesSet(
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer, s282OilBurner: FittingRule.AlwaysFitted);
        Assert.True(ledger.IsFitted(UpgradeMask.S282OilBurner, always, UpgradeScope.FleetWide, inCareer: false, LocoB));
        Assert.Equal(UpgradeMask.S282OilBurner | UpgradeMask.S282TwoPersonCab | UpgradeMask.S060OilBurner, UpgradeKeys.Alternatives);
        Assert.True(UpgradeKeys.Allows("LocoS282A", UpgradeMask.S282OilBurner));
        Assert.False(UpgradeKeys.Allows("LocoS060", UpgradeMask.S282OilBurner));
    }

    [Fact]
    public void BackToCoalTakesOneEnginesOilOutAndLeavesItsCoalFittingsAndTheOthers()
    {
        var ledger = new UpgradeLedger();
        Assert.True(ledger.Buy(UpgradeMask.S282Stoker | UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoB));
        Assert.True(ledger.CanRevert(UpgradeMask.S282OilBurner, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, inCareer: true, LocoA));

        Assert.True(ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoA));
        Assert.False(ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        // Its coal fittings bought before are its own again; the other engine keeps its oil.
        Assert.Equal(UpgradeMask.S282Stoker | UpgradeMask.BrickArch, ledger.LocomotiveBought[LocoA]);
        Assert.True(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        Assert.False(ledger.CanRevert(UpgradeMask.S282OilBurner, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, inCareer: true, LocoA));

        // Bought again, it is a new purchase.
        Assert.True(ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));

        // An engine whose only purchase was oil leaves no empty record.
        Assert.True(ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoB));
        Assert.False(ledger.LocomotiveBought.ContainsKey(LocoB));
    }

    [Fact]
    public void BackToCoalOnlyWhereBuyInCareerAppliesToThatEngine()
    {
        var ledger = new UpgradeLedger();
        ledger.Buy(UpgradeMask.S282OilBurner | UpgradeMask.S282Booster, UpgradeScope.PerLocomotive, LocoA);
        bool Can(FittingRule rule, UpgradeScope scope, bool inCareer, string guid) =>
            ledger.CanRevert(UpgradeMask.S282OilBurner, rule, scope, inCareer, guid);

        Assert.True(Can(FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoA));
        // The menu's rule decides.
        Assert.False(Can(FittingRule.AlwaysFitted, UpgradeScope.PerLocomotive, true, LocoA));
        Assert.False(Can(FittingRule.NeverFitted, UpgradeScope.PerLocomotive, true, LocoA));
        // Sandbox, fleet-wide, another engine, or none.
        Assert.False(Can(FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, false, LocoA));
        Assert.False(Can(FittingRule.BuyInCareer, UpgradeScope.FleetWide, true, LocoA));
        Assert.False(Can(FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoB));
        Assert.False(Can(FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, null!));
        // An improvement is never taken back.
        Assert.False(ledger.CanRevert(UpgradeMask.S282Booster, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoA));
        Assert.False(ledger.Revert(UpgradeMask.S282Booster, UpgradeScope.PerLocomotive, LocoA));
        Assert.False(ledger.Revert(UpgradeMask.S282Booster | UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsBought(UpgradeMask.S282Booster, UpgradeScope.PerLocomotive, LocoA));

        // Oil bought for the whole fleet stays on every engine: one engine can't go back alone.
        ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide);
        Assert.False(Can(FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoA));
        Assert.True(ledger.BoughtForLocomotive(UpgradeMask.S282OilBurner, LocoA));
    }

    [Fact]
    public void FleetWideBackToCoalTakesTheFleetsOilAndLeavesEachEnginesOwn()
    {
        var ledger = new UpgradeLedger();
        ledger.Buy(UpgradeMask.S282Stoker | UpgradeMask.S282OilBurner, UpgradeScope.FleetWide);
        bool Fleet(FittingRule rule, bool inCareer) => ledger.CanRevert(UpgradeMask.S282OilBurner, rule, UpgradeScope.FleetWide, inCareer, null);
        Assert.True(Fleet(FittingRule.BuyInCareer, true));
        Assert.False(Fleet(FittingRule.AlwaysFitted, true));
        Assert.False(Fleet(FittingRule.NeverFitted, true));
        Assert.False(Fleet(FittingRule.BuyInCareer, false));
        Assert.False(ledger.CanRevert(UpgradeMask.S282Stoker, FittingRule.BuyInCareer, UpgradeScope.FleetWide, true, null));
        Assert.False(ledger.Revert(UpgradeMask.S282Stoker, UpgradeScope.FleetWide));

        Assert.True(ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide));
        Assert.False(ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide));
        Assert.Equal(UpgradeMask.S282Stoker, ledger.FleetBought);
        Assert.False(Fleet(FittingRule.BuyInCareer, true));
        foreach (var loco in new[] { LocoA, LocoB, null })
            Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, loco));
        // Bought again, a new purchase.
        Assert.True(ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide));
    }

    [Fact]
    public void BackToCoalAcrossAScopeChangeFollowsEachScopesOwnPurchases()
    {
        // Bought per locomotive, then the career switched to fleet-wide: the fleet has no oil to take back,
        // and every S282 is coal there; back per locomotive, that engine is oil again and its own Back to coal returns.
        var ledger = new UpgradeLedger();
        ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, LocoA);
        Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoA));
        Assert.False(ledger.CanRevert(UpgradeMask.S282OilBurner, FittingRule.BuyInCareer, UpgradeScope.FleetWide, true, null));
        Assert.False(ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide));
        Assert.True(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.True(ledger.CanRevert(UpgradeMask.S282OilBurner, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoA));

        // Bought fleet-wide, then per locomotive: every engine has it, and none goes back alone. The fleet's
        // Back to coal leaves an engine's own purchase, which per locomotive keeps that engine oil.
        ledger.Buy(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide);
        Assert.True(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        Assert.False(ledger.CanRevert(UpgradeMask.S282OilBurner, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoA));
        Assert.False(ledger.CanRevert(UpgradeMask.S282OilBurner, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoB));
        Assert.True(ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide));
        Assert.True(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.S282OilBurner, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        Assert.True(ledger.CanRevert(UpgradeMask.S282OilBurner, FittingRule.BuyInCareer, UpgradeScope.PerLocomotive, true, LocoA));
    }

    [Fact]
    public void FleetWidePurchaseFitsEveryLocomotive()
    {
        var ledger = new UpgradeLedger();
        Assert.True(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.FleetWide));
        Assert.False(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.FleetWide));
        Assert.True(ledger.Buy(UpgradeMask.S282Stoker, UpgradeScope.FleetWide));

        Assert.True(ledger.IsFitted(UpgradeMask.BrickArch, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoA));
        Assert.True(ledger.IsFitted(UpgradeMask.BrickArch, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoB));
        Assert.True(ledger.IsFitted(UpgradeMask.S282Stoker, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, null));
        Assert.False(ledger.IsFitted(UpgradeMask.S282Booster, UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoA));
    }

    [Fact]
    public void PerLocomotivePurchasesStayIndependentAcrossEngines()
    {
        var ledger = new UpgradeLedger();
        Assert.True(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.OverFireJets, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282Stoker, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282FeedPump, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282Booster, UpgradeScope.PerLocomotive, LocoA));

        Assert.True(ledger.Buy(UpgradeMask.AutomaticFireDoor, UpgradeScope.PerLocomotive, LocoB));
        Assert.True(ledger.Buy(UpgradeMask.SniftingValves, UpgradeScope.PerLocomotive, LocoB));

        Assert.True(ledger.Buy(UpgradeMask.DriftingValve, UpgradeScope.PerLocomotive, LocoC));
        Assert.True(ledger.Buy(UpgradeMask.ByPassValves, UpgradeScope.PerLocomotive, LocoC));

        var maskA = ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA);
        var maskB = ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB);
        var maskC = ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoC);
        var maskNone = ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, null);

        Assert.Equal(UpgradeMask.BrickArch | UpgradeMask.OverFireJets | UpgradeMask.S282Stoker | UpgradeMask.S282FeedPump | UpgradeMask.S282Booster, maskA);
        Assert.Equal(UpgradeMask.AutomaticFireDoor | UpgradeMask.SniftingValves, maskB);
        Assert.Equal(UpgradeMask.DriftingValve | UpgradeMask.ByPassValves, maskC);
        Assert.Equal(UpgradeMask.None, maskNone);
    }

    [Fact]
    public void OverFireJetsRequireBrickArchOnTheSameLocomotive()
    {
        var ledger = new UpgradeLedger();
        // Loco A has arch; Loco B has jets recorded without arch (e.g. edited save).
        ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA);
        ledger.Buy(UpgradeMask.OverFireJets, UpgradeScope.PerLocomotive, LocoB);

        Assert.True(ledger.IsFitted(UpgradeMask.BrickArch, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.OverFireJets, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.BrickArch, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        Assert.False(ledger.IsFitted(UpgradeMask.OverFireJets, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));

        // Even if jets are set AlwaysFitted while arch is BuyInCareer, Loco B still has no jets until it buys its own arch.
        var jetsAlways = new UpgradeRulesSet(
            FittingRule.BuyInCareer, FittingRule.AlwaysFitted, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer);
        Assert.True(ledger.IsFitted(UpgradeMask.OverFireJets, jetsAlways, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.False(ledger.IsFitted(UpgradeMask.OverFireJets, jetsAlways, UpgradeScope.PerLocomotive, inCareer: true, LocoB));

        // Buying the arch on Loco B immediately enables its jets.
        ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoB);
        Assert.True(ledger.IsFitted(UpgradeMask.OverFireJets, UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
    }

    [Fact]
    public void AlwaysAndNeverRulesOverrideBoughtStateInBothScopes()
    {
        var ledger = new UpgradeLedger();
        ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA);
        ledger.Buy(UpgradeMask.OverFireJets, UpgradeScope.PerLocomotive, LocoA);
        ledger.Buy(UpgradeMask.S282Stoker, UpgradeScope.FleetWide);

        var rules = new UpgradeRulesSet(
            brickArch: FittingRule.NeverFitted,
            overFireJets: FittingRule.AlwaysFitted,
            automaticFireDoor: FittingRule.AlwaysFitted,
            sniftingValves: FittingRule.BuyInCareer,
            driftingValve: FittingRule.BuyInCareer,
            byPassValves: FittingRule.BuyInCareer,
            s282Stoker: FittingRule.NeverFitted,
            s282FeedPump: FittingRule.AlwaysFitted,
            s282Booster: FittingRule.BuyInCareer);

        // Arch is NeverFitted -> Jets cannot be fitted even when AlwaysFitted.
        var perLoco = ledger.Resolve(rules, UpgradeScope.PerLocomotive, inCareer: true, LocoA);
        Assert.Equal(UpgradeMask.AutomaticFireDoor | UpgradeMask.S282FeedPump, perLoco);

        // Fleet-wide stoker was bought, but NeverFitted disables it.
        var fleet = ledger.Resolve(rules, UpgradeScope.FleetWide, inCareer: true, LocoA);
        Assert.Equal(UpgradeMask.AutomaticFireDoor | UpgradeMask.S282FeedPump, fleet);
    }

    [Fact]
    public void SwitchingScopesPreservesBothFleetAndPerLocomotiveRecords()
    {
        var ledger = new UpgradeLedger();
        // Legacy career save had fleet-wide BrickArch and S282Booster.
        ledger.Load(UpgradeMask.BrickArch | UpgradeMask.S282Booster, null);
        Assert.True(ledger.IsBought(UpgradeMask.BrickArch, UpgradeScope.FleetWide));
        // Switching to PerLocomotive keeps prior fleet-wide purchases fitted on every engine.
        Assert.True(ledger.IsBought(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.IsBought(UpgradeMask.S282Booster, UpgradeScope.PerLocomotive, LocoB));
        Assert.False(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA));

        // Player switches to PerLocomotive and upgrades LocoA with OverFireJets and Stoker.
        // OverFireJets works on LocoA because the prior fleet-wide BrickArch stays fitted.
        Assert.True(ledger.Buy(UpgradeMask.OverFireJets, UpgradeScope.PerLocomotive, LocoA));
        Assert.True(ledger.Buy(UpgradeMask.S282Stoker, UpgradeScope.PerLocomotive, LocoA));
        Assert.Equal(UpgradeMask.BrickArch | UpgradeMask.OverFireJets | UpgradeMask.S282Stoker | UpgradeMask.S282Booster,
            ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.Equal(UpgradeMask.BrickArch | UpgradeMask.S282Booster,
            ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));

        // Switching back to FleetWide keeps the original fleet-wide purchases intact and does not leak LocoA's upgrades.
        Assert.Equal(UpgradeMask.BrickArch | UpgradeMask.S282Booster,
            ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.FleetWide, inCareer: true, LocoB));

        // Reloading both sets together preserves everything without duplicating fleet flags per locomotive.
        var reloaded = new UpgradeLedger();
        reloaded.Load(ledger.FleetBought, ledger.LocomotiveBought);
        Assert.Equal(ledger.FleetBought, reloaded.FleetBought);
        Assert.Single(reloaded.LocomotiveBought);
        Assert.Equal(UpgradeMask.OverFireJets | UpgradeMask.S282Stoker, reloaded.LocomotiveBought[LocoA]);
    }

    [Fact]
    public void FleetToPerLocomotiveSwitchKeepsPriorFleetPurchasesAndScopesNewOnes()
    {
        var ledger = new UpgradeLedger();
        Assert.True(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.FleetWide));
        Assert.True(ledger.Buy(UpgradeMask.OverFireJets, UpgradeScope.FleetWide));
        Assert.True(ledger.Buy(UpgradeMask.S282Stoker, UpgradeScope.FleetWide));

        // Switching an existing career to PerLocomotive keeps all fleet-wide upgrades on every engine.
        var expectedFleet = UpgradeMask.BrickArch | UpgradeMask.OverFireJets | UpgradeMask.S282Stoker;
        Assert.Equal(expectedFleet, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.Equal(expectedFleet, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));
        Assert.Equal(expectedFleet, ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, null));

        // New purchases in PerLocomotive mode apply only to the selected locomotive.
        Assert.True(ledger.Buy(UpgradeMask.S282FeedPump, UpgradeScope.PerLocomotive, LocoA));
        Assert.Equal(expectedFleet | UpgradeMask.S282FeedPump,
            ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
        Assert.Equal(expectedFleet,
            ledger.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, LocoB));

        // NeverFitted rules still override prior fleet-wide purchases in PerLocomotive mode.
        var archNever = new UpgradeRulesSet(
            FittingRule.NeverFitted, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer,
            FittingRule.BuyInCareer, FittingRule.BuyInCareer, FittingRule.BuyInCareer);
        Assert.Equal(UpgradeMask.S282Stoker | UpgradeMask.S282FeedPump,
            ledger.Resolve(archNever, UpgradeScope.PerLocomotive, inCareer: true, LocoA));
    }

    [Fact]
    public void InvalidOrEmptyGuidsAreRejectedAndValidGuidsAreTrimmed()
    {
        var ledger = new UpgradeLedger();
        Assert.False(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, null));
        Assert.False(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, ""));
        Assert.False(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, "   "));
        Assert.False(ledger.Buy(UpgradeMask.None, UpgradeScope.FleetWide));
        Assert.False(ledger.HasAnyBought);

        Assert.True(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, " " + LocoA + " "));
        Assert.True(ledger.IsBought(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA));
        Assert.False(ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, LocoA));

        // Unknown high bits and blank GUIDs are dropped on Load.
        ledger.Load((UpgradeMask)0xFFFF, new[]
        {
            new KeyValuePair<string, UpgradeMask>("", UpgradeMask.BrickArch),
            new KeyValuePair<string, UpgradeMask>(LocoB, UpgradeMask.None),
            new KeyValuePair<string, UpgradeMask>(LocoC, (UpgradeMask)0xFFFF),
        });
        Assert.Equal(UpgradeMask.All, ledger.FleetBought);
        Assert.Single(ledger.LocomotiveBought);
        Assert.Equal(UpgradeMask.All, ledger.LocomotiveBought[LocoC]);
    }

    [Fact]
    public void LiveryEligibilityAndUpgradeCountsMatchStockEngines()
    {
        Assert.Equal(UpgradeMask.All & ~UpgradeMask.S060OilBurner, UpgradeKeys.AllowedForLivery("LocoS282A"));
        Assert.Equal(13, UpgradeKeys.Count(UpgradeKeys.AllowedForLivery("LocoS282A")));

        var s060 = UpgradeKeys.AllowedForLivery("LocoS060");
        Assert.Equal(8, UpgradeKeys.Count(s060));
        Assert.True((s060 & UpgradeMask.BrickArch) != 0);
        Assert.True((s060 & UpgradeMask.OverFireJets) != 0);
        Assert.True((s060 & UpgradeMask.AutomaticFireDoor) != 0);
        Assert.True((s060 & UpgradeMask.SniftingValves) != 0);
        Assert.True((s060 & UpgradeMask.DriftingValve) != 0);
        Assert.True((s060 & UpgradeMask.ByPassValves) != 0);
        Assert.Equal(UpgradeMask.None, s060 & (UpgradeMask.S282Stoker | UpgradeMask.S282FeedPump | UpgradeMask.S282Booster | UpgradeMask.S282SecondAirPump));

        Assert.Equal(UpgradeMask.None, UpgradeKeys.AllowedForLivery("LocoS282B"));
        Assert.Equal(UpgradeMask.None, UpgradeKeys.AllowedForLivery("Jk3A"));
        Assert.Equal(UpgradeMask.None, UpgradeKeys.AllowedForLivery("S464-730"));
        Assert.Equal(UpgradeMask.None, UpgradeKeys.AllowedForLivery(null));

        Assert.True(UpgradeKeys.IsEligibleLivery("LocoS282A"));
        Assert.True(UpgradeKeys.IsEligibleLivery("LocoS060"));
        Assert.False(UpgradeKeys.IsEligibleLivery("LocoS282B"));
        Assert.False(UpgradeKeys.IsEligibleLivery("S464-730"));
        Assert.False(UpgradeKeys.IsEligibleLivery(null));

        Assert.True(UpgradeKeys.Allows("LocoS282A", UpgradeMask.S282Stoker));
        Assert.False(UpgradeKeys.Allows("LocoS060", UpgradeMask.S282Stoker));
        Assert.True(UpgradeKeys.Allows("LocoS060", UpgradeMask.AutomaticFireDoor));
        Assert.False(UpgradeKeys.Allows("LocoS060", UpgradeMask.None));
    }

    [Fact]
    public void OwnedListKeepsEligibleEnginesOnceOrderedByCarId()
    {
        var list = OwnedLocomotivePicker.Order(new[]
        {
            new OwnedLocomotive("s282-b", "S282-310", "LocoS282A"),
            // Ineligible: a diesel, a tender, an engine without a GUID.
            new OwnedLocomotive("de2", "DE2-001", "LocoDE2"),
            new OwnedLocomotive("tender", "S282-310T", "LocoS282B"),
            new OwnedLocomotive(" ", "S282-999", "LocoS282A"),
            new OwnedLocomotive("s060", "S060-012", "LocoS060"),
            new OwnedLocomotive("s282-a", "S282-042", "LocoS282A"),
            // The same engine twice: listed once.
            new OwnedLocomotive("s060", "S060-012", "LocoS060"),
        });

        Assert.Equal(new[] { "S060-012", "S282-042", "S282-310" }, list.Select(e => e.Id));
        Assert.Empty(OwnedLocomotivePicker.Order(null));
    }

    [Fact]
    public void PickerStartsOnTheListAndGoesBackToTheEngineLeft()
    {
        var picker = new OwnedLocomotivePicker();
        Assert.True(picker.OnList);
        Assert.Null(picker.Picked);
        Assert.False(picker.Pick(0));

        picker.Refresh(new[]
        {
            new OwnedLocomotive("s282-a", "S282-042", "LocoS282A"),
            new OwnedLocomotive("s060", "S060-012", "LocoS060"),
        });
        Assert.True(picker.OnList);
        Assert.Equal(2, picker.Engines.Count);

        Assert.False(picker.Pick(2));
        Assert.True(picker.OnList);
        Assert.True(picker.Pick(1));
        Assert.False(picker.OnList);
        Assert.Equal("S282-042", picker.Picked?.Id);

        // A refresh that still owns the engine keeps it picked, wherever it now sorts.
        picker.Refresh(new[]
        {
            new OwnedLocomotive("s282-a", "S282-042", "LocoS282A"),
            new OwnedLocomotive("s060", "S060-012", "LocoS060"),
            new OwnedLocomotive("s282-z", "S282-999", "LocoS282A"),
        });
        Assert.Equal("s282-a", picker.PickedGuid);

        Assert.Equal(1, picker.Back());
        Assert.True(picker.OnList);
        Assert.Equal(-1, picker.Back());

        // An engine no longer owned while picked: back to the list.
        Assert.True(picker.Pick(2));
        picker.Refresh(new[] { new OwnedLocomotive("s060", "S060-012", "LocoS060") });
        Assert.True(picker.OnList);
        Assert.Null(picker.Picked);

        // None owned: an empty list, nothing to pick.
        picker.Refresh(new OwnedLocomotive[0]);
        Assert.Empty(picker.Engines);
        Assert.False(picker.Pick(0));
    }

    [Fact]
    public void WrappingVersionComparisonAcceptsNewerAndEqualAndRejectsOlder()
    {
        Assert.True(UpgradeLedger.VersionAtLeast(5, 5));
        Assert.True(UpgradeLedger.VersionAtLeast(6, 5));
        Assert.False(UpgradeLedger.VersionAtLeast(4, 5));
        Assert.True(UpgradeLedger.VersionAtLeast(0, 65535));
        Assert.True(UpgradeLedger.VersionAtLeast(2, 65534));
        Assert.False(UpgradeLedger.VersionAtLeast(65535, 0));
    }

    private static readonly Guid Coal = new Guid("0a3c1f50-1111-4222-8333-944455556666");
    private static readonly Guid Oil = new Guid("7be2d9aa-aaaa-4bbb-8ccc-dddddddddddd");

    private static byte[] Written(params HostLocomotive[] locomotives)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        HostLocomotives.Write(writer, locomotives);
        writer.Flush();
        return stream.ToArray();
    }

    private static HostLocomotive[] Read(byte[] data)
    {
        Assert.True(TryRead(data, out var locomotives));
        return locomotives;
    }

    private static bool TryRead(byte[] data, out HostLocomotive[] locomotives)
    {
        using var reader = new BinaryReader(new MemoryStream(data));
        return HostLocomotives.TryRead(reader, out locomotives);
    }

    private static void AssertUnread(byte[] data)
    {
        Assert.False(TryRead(data, out var locomotives));
        Assert.Empty(locomotives);
    }

    [Fact]
    public void HostLocomotivesRoundTripTheirGuidMaskAndBuiltState()
    {
        var sent = new[]
        {
            new HostLocomotive(Coal, UpgradeMask.S282Stoker | UpgradeMask.S282OilBurner, builtOil: false),
            new HostLocomotive(Oil, UpgradeMask.S282OilBurner, builtOil: true),
            new HostLocomotive(Guid.NewGuid(), UpgradeMask.SniftingValves),
        };

        Assert.Equal(sent, Read(Written(sent)));
        Assert.Empty(Read(Written()));
    }

    [Fact]
    public void HostLocomotivesFromACutShortOrOverlongPacketDoNotReadAndAreNone()
    {
        AssertUnread(new byte[0]);
        AssertUnread(new byte[1]);
        var whole = Written(new HostLocomotive(Coal, UpgradeMask.None, false), new HostLocomotive(Oil, UpgradeMask.None, true));
        for (var length = 0; length < whole.Length; length++)
            AssertUnread(whole.Take(length).ToArray());
        var overlong = (byte[])whole.Clone();
        BitConverter.GetBytes((ushort)(HostLocomotives.Max + 1)).CopyTo(overlong, 0);
        AssertUnread(overlong);
    }

    [Fact]
    public void HostLocomotivesWriteNoMoreThanTheMostAPacketCarries()
    {
        var many = Enumerable.Range(1, HostLocomotives.Max + 40)
            .Select(i => new HostLocomotive(new Guid(i, 0, 0, new byte[8]), UpgradeMask.None)).ToArray();

        Assert.Equal(many.Take(HostLocomotives.Max), Read(Written(many)));
    }

    [Fact]
    public void HostLocomotivesAreFoundByGuidInAnyCaseAndReplacedWhole()
    {
        var known = new HostLocomotives();
        Assert.True(known.Replace(new[] { new HostLocomotive(Coal, UpgradeMask.S282Stoker, false), new HostLocomotive(Oil, UpgradeMask.S282OilBurner, true) }));
        Assert.True(known.TryGet(Coal.ToString().ToUpperInvariant(), out var coal));
        Assert.Equal(UpgradeMask.S282Stoker, coal.Mask);
        Assert.False(coal.BuiltOil);
        Assert.True(known.TryGet(Oil.ToString("B"), out var oil));
        Assert.True(oil.BuiltOil);
        Assert.False(known.TryGet(null, out _));
        Assert.False(known.TryGet("not a guid", out _));

        // The same word, whatever its order, changes nothing; a changed or missing entry does.
        Assert.False(known.Replace(new[] { new HostLocomotive(Oil, UpgradeMask.S282OilBurner, true), new HostLocomotive(Coal, UpgradeMask.S282Stoker, false) }));
        Assert.True(known.Replace(new[] { new HostLocomotive(Oil, UpgradeMask.S282OilBurner, false) }));
        Assert.False(known.TryGet(Coal.ToString(), out _));
        known.Clear();
        Assert.Equal(0, known.Count);
        Assert.False(known.Replace(null));
    }

    [Fact]
    public void ADeletedLocomotiveKeepsItsMaskAndNotHowItWasBuilt()
    {
        var known = new HostLocomotives();
        known.Replace(new[] { new HostLocomotive(Coal, UpgradeMask.S282OilBurner, false), new HostLocomotive(Oil, UpgradeMask.None, true) });

        Assert.True(known.ForgetBuilt(Coal.ToString().ToUpperInvariant()));
        Assert.True(known.TryGet(Coal.ToString(), out var deleted));
        Assert.Null(deleted.BuiltOil);
        Assert.Equal(UpgradeMask.S282OilBurner, deleted.Mask);
        Assert.True(known.TryGet(Oil.ToString(), out var other));
        Assert.True(other.BuiltOil);

        Assert.False(known.ForgetBuilt(Coal.ToString()));
        Assert.False(known.ForgetBuilt(Guid.NewGuid().ToString()));
        Assert.False(known.ForgetBuilt(null));

        // The host's word on the one spawned again is news.
        Assert.True(known.Replace(new[] { new HostLocomotive(Coal, UpgradeMask.S282OilBurner, true), new HostLocomotive(Oil, UpgradeMask.None, true) }));
    }

    [Fact]
    public void ANetworkIdsMaskIsNeverACarsThatTheHostNamesOrWouldNameByGuid()
    {
        var known = new HostLocomotives();
        // An older host names none: its network IDs are all there is to go by.
        Assert.Equal(UpgradeMask.BrickArch, known.MaskFor(Coal.ToString(), UpgradeMask.BrickArch));
        Assert.Equal(UpgradeMask.BrickArch, known.MaskFor(null, UpgradeMask.BrickArch));

        known.Replace(new[] { new HostLocomotive(Coal, UpgradeMask.S282Stoker, false) });
        Assert.Equal(UpgradeMask.S282Stoker, known.MaskFor(Coal.ToString(), UpgradeMask.BrickArch));
        Assert.Null(known.MaskFor(Oil.ToString(), UpgradeMask.BrickArch));
        Assert.Equal(UpgradeMask.BrickArch, known.MaskFor("not a guid", UpgradeMask.BrickArch));

        // More than a packet carries come in parts, so the host has still named them all; past the most parts it has left some out.
        known.Replace(Enumerable.Range(1, HostLocomotives.Max + 1).Select(i => new HostLocomotive(new Guid(i, 0, 0, new byte[8]), UpgradeMask.None)));
        Assert.Null(known.MaskFor(Oil.ToString(), UpgradeMask.BrickArch));
        known.Replace(Enumerable.Range(1, HostLocomotives.Max * HostLocomotives.MaxParts).Select(i => new HostLocomotive(new Guid(i, 0, 0, new byte[8]), UpgradeMask.None)));
        Assert.Equal(UpgradeMask.BrickArch, known.MaskFor(Oil.ToString(), UpgradeMask.BrickArch));
    }

    [Fact]
    public void AnEmptyGuidNamesNoLocomotive()
    {
        // What the Multiplayer mod gives a car whose GUID it can't read: more than one car may carry it.
        var known = new HostLocomotives();
        Assert.False(known.Replace(new[] { new HostLocomotive(Guid.Empty, UpgradeMask.S282OilBurner, true) }));
        Assert.False(known.TryGet(Guid.Empty.ToString(), out _));
        Assert.False(HostLocomotive.TryParseGuid(Guid.Empty.ToString(), out _));
    }
}
