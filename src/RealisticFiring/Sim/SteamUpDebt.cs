using System;
using System.Collections.Generic;
using System.Linq;
using DV;
using DV.JObjectExtstensions;
using DV.ServicePenalty;
using DV.Utils;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// What a shed crew's labor costs on one engine, owed at the career manager: flat, apart from the tender's
    /// resources and the environmental meter. Kept in the game's save, not the engine's: an engine cleared away, or
    /// put back from its garage or a failed rebuild as it once stood, neither loses the bill nor brings a paid one back.
    /// </summary>
    internal sealed class SteamUpDebt : DisplayableDebt
    {
        internal const string SaveKey = "RealisticFiring_SteamUpFees";

        private static readonly Dictionary<string, SteamUpDebt> Bills = new Dictionary<string, SteamUpDebt>();

        // The career manager of the game loaded, and the save its bills were read from.
        private static CareerManagerDebtController kiosk;
        private static SaveGameData readFrom;

        private readonly string engine;
        private float price;
        private bool listed;

        private SteamUpDebt(string engine) => this.engine = engine;

        /// <summary>The bill of the engine with this ID; one kept by nothing without an ID (offline checks).</summary>
        internal static SteamUpDebt For(string engine)
        {
            if (string.IsNullOrEmpty(engine))
                return new SteamUpDebt(null);
            if (!Bills.TryGetValue(engine, out var bill))
                Bills[engine] = bill = new SteamUpDebt(engine);
            return bill;
        }

        /// <summary>Lists the save's bills once its game is up. A guest's are the host's.</summary>
        internal static void Load()
        {
            // The main menu counts as a loaded world, and asking for the game's managers there would make them.
            if (PlayerManager.PlayerTransform == null || !WorldStreamingInit.IsLoaded || Net.InHostsWorld)
                return;
            var data = SingletonBehaviour<SaveGameManager>.Instance?.data;
            if (data == null || kiosk != null && ReferenceEquals(data, readFrom))
                return;
            kiosk = SingletonBehaviour<CareerManagerDebtController>.Instance;
            if (kiosk == null)
                return;
            readFrom = data;
            Read(Upgrades.Fittings.InCareer ? readFrom?.GetJObject(SaveKey) : null);
        }

        /// <summary>The bills in <paramref name="saved"/>, in place of any an earlier game left; a damaged one is passed over.</summary>
        internal static void Read(JObject saved)
        {
            Bills.Clear();
            if (saved == null)
                return;
            foreach (var bill in saved.Properties())
            {
                if (bill.Name.Length == 0 || bill.Value.Type != JTokenType.Integer && bill.Value.Type != JTokenType.Float)
                    continue;
                var due = (double)bill.Value;
                if (due > 0 && due <= 1e8 && due == Math.Truncate(due))
                    For(bill.Name).Set((float)due);
            }
        }

        /// <summary>The bills still owed, by engine.</summary>
        internal static JObject Write() => new JObject(Bills.Where(b => b.Value.price > 0f).Select(b => new JProperty(b.Key, b.Value.price)));

        internal void Add(float more) => Set(price + more);

        private void Set(float amount)
        {
            price = amount;
            if (engine == null || listed || kiosk == null)
                return;
            listed = true;
            kiosk.RegisterDebt(this);
        }

        public override string ID => engine + " steam up";
        public override DebtType GetDebtType() => DebtType.ExistingOther;
        public override float GetTotalPrice() => price;
        public override CarDebtData[] GetCarDebts() => Array.Empty<CarDebtData>();
        public override void UpdateDebtState() => UpdateActivationTime();
        public override void Pay()
        {
            base.Pay();
            Settle();
        }

        /// <summary>Paid: nothing owed. (Offline checks call this; <see cref="Pay"/> also counts it toward the insurance.)</summary>
        internal void Settle()
        {
            price = 0f;
            ClearActivationTime();
        }

        [HarmonyPatch(typeof(SaveGameManager), "UpdateInternalData")]
        private static class Saving
        {
            private static void Postfix(SaveGameManager __instance)
            {
                try
                {
                    var data = __instance.data;
                    // Only the save they were read from: before that its own stand.
                    if (kiosk == null || data == null || !ReferenceEquals(data, readFrom))
                        return;
                    var owed = Write();
                    if (owed.HasValues || data.GetJObject(SaveKey) != null)
                        data.SetJObject(SaveKey, owed);
                }
                catch (Exception e)
                {
                    Main.Mod?.Logger.Error($"Saving the shed crews' fees failed: {e}");
                }
            }
        }
    }
}
