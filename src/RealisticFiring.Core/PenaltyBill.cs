using System;
using System.Globalization;

namespace RealisticFiring.Core
{
    /// <summary>The penalty fees Realistic Firing adds to an engine's environmental fee.</summary>
    public enum PenaltyFee
    {
        /// <summary>The ashpan dumped outside a service area.</summary>
        AshDump,

        /// <summary>Heavy smoke kept up in a town.</summary>
        TownSmoke,
    }

    /// <summary>Where a penalty fee goes.</summary>
    public enum PenaltyRoute
    {
        /// <summary>Nowhere: a multiplayer guest, whose host bills it.</summary>
        None,

        /// <summary>The engine's stock environmental meter, which the game bills at the career manager.</summary>
        StockMeter,

        /// <summary>The player's wallet at once: an engine whose environmental fee the game ignores.</summary>
        Wallet,
    }

 public static class PenaltyRouting
    {
        public static PenaltyRoute For(bool client, bool career, bool environmentIgnored) =>
            client ? PenaltyRoute.None
            : environmentIgnored && career ? PenaltyRoute.Wallet
            : PenaltyRoute.StockMeter;
    }

    /// <summary>
    /// One engine's penalty fees owed to the wallet, gathered so each is
    /// paid once with one notice: an ash dump once the hopper has been shut
    /// <see cref="QuietSeconds"/>, a town's smoke at least every
    /// <see cref="MostHeldSeconds"/> while it goes on. Paid in whole cents;
    /// less than a cent left when a fee falls quiet is let go. Not saved: a
    /// fee still gathering when the game saves is let go.
    /// </summary>
    public sealed class PenaltyBill
    {
        /// <summary>A fee is paid once it has added nothing for this long, s.</summary>
        public const double QuietSeconds = 2.0;

        /// <summary>A fee still adding is paid at least this often, s.</summary>
        public const double MostHeldSeconds = 60.0;

        private struct Account
        {
            public double Dollars;
            public double First;
            public double Last;
            public bool Open;
        }

        private readonly Account[] accounts = new Account[2];

        /// <summary>Whether any fee is gathering.</summary>
        public bool HasPending => accounts[0].Open || accounts[1].Open;

        /// <summary>Dollars gathering for <paramref name="fee"/>.</summary>
        public double Pending(PenaltyFee fee) => accounts[(int)fee].Dollars;

        /// <summary>Adds <paramref name="dollars"/> to <paramref name="fee"/> at <paramref name="now"/>, s. Returns false, adding nothing, for a bad amount.</summary>
        public bool Accrue(PenaltyFee fee, double dollars, double now)
        {
            if (!(dollars > 0.0) || double.IsInfinity(dollars) || double.IsNaN(now) || double.IsInfinity(now))
                return false;
            ref var a = ref accounts[(int)fee];
            if (!a.Open)
            {
                a.Open = true;
                a.First = now;
            }
            a.Dollars += dollars;
            a.Last = now;
            return true;
        }

        /// <summary>
        /// Takes the first fee due at <paramref name="now"/>, s, in whole
        /// cents, or returns false when none is. Call until it returns false.
        /// </summary>
        public bool TryTakeDue(double now, out PenaltyFee fee, out double dollars)
        {
            for (var i = 0; i < accounts.Length; i++)
            {
                ref var a = ref accounts[i];
                if (!a.Open)
                    continue;
                var quiet = now - a.Last >= QuietSeconds;
                if (!quiet && now - a.First < MostHeldSeconds)
                    continue;
                // Whole cents, a hair's rounding forgiven (a $180 fee summed from many small amounts).
                var cents = Math.Floor(a.Dollars * 100.0 + 1e-3) / 100.0;
                if (quiet)
                {
                    a = default;
                }
                else
                {
                    a.Dollars = Math.Max(0.0, a.Dollars - cents);
                    a.First = now;
                }
                if (!(cents > 0.0))
                    continue;
                fee = (PenaltyFee)i;
                dollars = cents;
                return true;
            }
            fee = default;
            dollars = 0.0;
            return false;
        }

        /// <summary>Lets every gathering fee go.</summary>
        public void Clear() => Array.Clear(accounts, 0, accounts.Length);

        /// <summary>What a wallet holding <paramref name="wallet"/> pays of <paramref name="due"/>: all of it, or all it has.</summary>
        public static double Payable(double due, double wallet) =>
            !(due > 0.0) || double.IsInfinity(due) || !(wallet > 0.0) ? 0.0 : Math.Min(due, wallet);

        /// <summary>
        /// The notice for <paramref name="fee"/>: what was paid of what was
        /// due. <paramref name="engine"/> names the engine, or is null.
        /// </summary>
        public static string Notice(PenaltyFee fee, double paid, double due, string engine = null)
        {
            var what = fee == PenaltyFee.AshDump ? "Ash dumped outside a service area" : "Heavy smoke in town";
            var on = string.IsNullOrEmpty(engine) ? "" : $" ({engine})";
            if (paid >= due)
                return $"{what}{on}: {Money(paid)} environmental fee paid from your wallet.";
            if (paid > 0.0)
                return $"{what}{on}: {Money(paid)} of a {Money(due)} environmental fee paid; your wallet is empty.";
            return $"{what}{on}: a {Money(due)} environmental fee, but your wallet is empty.";
        }

        private static string Money(double dollars) => "$" + dollars.ToString("N2", CultureInfo.InvariantCulture);
    }
}
