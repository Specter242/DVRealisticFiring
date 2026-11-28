using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

 public class PenaltyBillTests
{
    [Fact]
    public void OnlyAnOwnedEngineInACareerPaysFromTheWallet()
    {
        Assert.Equal(PenaltyRoute.Wallet, PenaltyRouting.For(client: false, career: true, environmentIgnored: true));
        // An ordinary engine keeps the stock meter, career or not, so it is never billed twice.
        Assert.Equal(PenaltyRoute.StockMeter, PenaltyRouting.For(client: false, career: true, environmentIgnored: false));
        Assert.Equal(PenaltyRoute.StockMeter, PenaltyRouting.For(client: false, career: false, environmentIgnored: false));
        // Outside a career the game's money does not apply: the meter, which the game ignores on owned engines.
        Assert.Equal(PenaltyRoute.StockMeter, PenaltyRouting.For(client: false, career: false, environmentIgnored: true));
        // A multiplayer guest bills nothing; the host does.
        Assert.Equal(PenaltyRoute.None, PenaltyRouting.For(client: true, career: true, environmentIgnored: true));
        Assert.Equal(PenaltyRoute.None, PenaltyRouting.For(client: true, career: true, environmentIgnored: false));
    }

    [Fact]
    public void AnAshDumpIsPaidOnceItsHopperHasBeenShutAWhile()
    {
        var bill = new PenaltyBill();
        // Held open 3 s at 0.1 s ticks: 50 kg at $3.60 a kg, in small amounts.
        for (var t = 0; t < 30; t++)
            Assert.True(bill.Accrue(PenaltyFee.AshDump, 50.0 / 30.0 * 3.6, t * 0.1));
        Assert.True(bill.HasPending);
        Assert.False(bill.TryTakeDue(2.9 + PenaltyBill.QuietSeconds - 0.01, out _, out _));
        Assert.True(bill.TryTakeDue(2.9 + PenaltyBill.QuietSeconds, out var fee, out var dollars));
        Assert.Equal(PenaltyFee.AshDump, fee);
        Assert.Equal(180.0, dollars, 6);
        Assert.False(bill.HasPending);
        Assert.False(bill.TryTakeDue(100.0, out _, out _));
    }

    [Fact]
    public void TownSmokeIsPaidAtLeastOnceAMinuteWhileItGoesOn()
    {
        var bill = new PenaltyBill();
        var paid = new List<double>();
        // $100 a minute in whole dollars ($1 each 0.6 s), for five minutes, then it stops.
        for (var tick = 0; tick <= 3000; tick++)
        {
            var t = tick * 0.1;
            if (tick > 0 && tick % 6 == 0)
                bill.Accrue(PenaltyFee.TownSmoke, 1.0, t);
            while (bill.TryTakeDue(t, out var fee, out var dollars))
            {
                Assert.Equal(PenaltyFee.TownSmoke, fee);
                paid.Add(dollars);
            }
        }
        while (bill.TryTakeDue(310.0, out _, out var rest))
            paid.Add(rest);
        Assert.Equal(500.0, paid.Sum(), 6);
        Assert.InRange(paid.Count, 5, 6);
        Assert.All(paid, d => Assert.InRange(d, 1.0, 101.0));
        Assert.False(bill.HasPending);
    }

    [Fact]
    public void FeesArePaidInWholeCentsAndTheirKindsApart()
    {
        var bill = new PenaltyBill();
        bill.Accrue(PenaltyFee.AshDump, 1.234, 0.0);
        bill.Accrue(PenaltyFee.TownSmoke, 0.004, 0.0);
        Assert.True(bill.TryTakeDue(PenaltyBill.QuietSeconds, out var fee, out var dollars));
        Assert.Equal(PenaltyFee.AshDump, fee);
        Assert.Equal(1.23, dollars, 6);
        // Under a cent, quiet: let go, no notice.
        Assert.False(bill.TryTakeDue(PenaltyBill.QuietSeconds, out _, out _));
        Assert.False(bill.HasPending);
    }

    [Fact]
    public void BadAmountsAddNothing()
    {
        var bill = new PenaltyBill();
        Assert.False(bill.Accrue(PenaltyFee.AshDump, 0.0, 0.0));
        Assert.False(bill.Accrue(PenaltyFee.AshDump, -5.0, 0.0));
        Assert.False(bill.Accrue(PenaltyFee.AshDump, double.NaN, 0.0));
        Assert.False(bill.Accrue(PenaltyFee.AshDump, double.PositiveInfinity, 0.0));
        Assert.False(bill.Accrue(PenaltyFee.AshDump, 5.0, double.NaN));
        Assert.False(bill.HasPending);
        bill.Accrue(PenaltyFee.TownSmoke, 5.0, 0.0);
        bill.Clear();
        Assert.False(bill.HasPending);
        Assert.Equal(0.0, bill.Pending(PenaltyFee.TownSmoke));
    }

    [Fact]
    public void TheWalletPaysWhatItHoldsAndNoMore()
    {
        Assert.Equal(90.0, PenaltyBill.Payable(90.0, 1000.0));
        Assert.Equal(40.0, PenaltyBill.Payable(90.0, 40.0));
        Assert.Equal(0.0, PenaltyBill.Payable(90.0, 0.0));
        Assert.Equal(0.0, PenaltyBill.Payable(90.0, -3.0));
        Assert.Equal(0.0, PenaltyBill.Payable(0.0, 1000.0));
        Assert.Equal(0.0, PenaltyBill.Payable(double.NaN, 1000.0));
    }

    [Fact]
    public void TheNoticeNamesTheFeeAndTheAmount()
    {
        Assert.Equal("Ash dumped outside a service area (S282-007): $1,234.50 environmental fee paid from your wallet.",
            PenaltyBill.Notice(PenaltyFee.AshDump, 1234.5, 1234.5, "S282-007"));
        Assert.Equal("Heavy smoke in town: $100.00 environmental fee paid from your wallet.",
            PenaltyBill.Notice(PenaltyFee.TownSmoke, 100.0, 100.0));
        Assert.Equal("Ash dumped outside a service area: $40.00 of a $90.00 environmental fee paid; your wallet is empty.",
            PenaltyBill.Notice(PenaltyFee.AshDump, 40.0, 90.0));
        Assert.Equal("Heavy smoke in town: a $90.00 environmental fee, but your wallet is empty.",
            PenaltyBill.Notice(PenaltyFee.TownSmoke, 0.0, 90.0));
    }
}
