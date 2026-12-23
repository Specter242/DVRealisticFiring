using RealisticFiring.Core;
using RealisticFiring.Patches;

namespace RealisticFiring
{
    /// <summary>
    /// The settings that shape a loco's sim, controls, and fittings, frozen
    /// when the game loads. They need a restart: read live, a change made
    /// mid-session would build new locos differently from those already
    /// built (audit 2026-10-10). In multiplayer, a guest inherits the host's
    /// session before trainsets spawn and restores its own on disconnect.
    /// Either way a part whose own patches are not all in
    /// (<see cref="CorePatches"/>) is off, whatever the settings or the host
    /// say (#450): everything that reads the session, and what is told to the
    /// other players, then has what this game does.
    /// </summary>
    internal sealed class Session
    {
        public bool RealisticFireboxes { get; private set; }
        public bool RealisticSmoke { get; private set; }
        /// <summary>The player's raw RealisticSmoke choice captured at load, before combining with RealisticFireboxes.</summary>
        public bool PreferRealisticSmoke { get; private set; }
        public bool CustomSmokeEffects { get; private set; }
        public bool RealisticInjectors { get; private set; }
        public bool InjectorSteamValves { get; private set; }
        public bool FusiblePlugs { get; private set; }
        public bool RealisticOilBurners { get; private set; }
        public bool FitBoosters { get; private set; }
        public bool FitFeedPumps { get; private set; }
        /// <summary>Whether the stock S282 is built with the mod's stoker: unless its upgrade is never fitted. Whether it works is <see cref="Upgrades.Fittings.Stoker"/>.</summary>
        public bool RetrofitS282Stoker { get; private set; }
        public bool StokerJams { get; private set; }
        /// <summary>Whether the stock S282 is built with the feed pump upgrade: unless it is never fitted. Whether it works is <see cref="Upgrades.Fittings.FeedPump"/>.</summary>
        public bool S282FeedPump { get; private set; }
        /// <summary>Whether the stock S282 is built with the booster upgrade: unless it is never fitted. Whether it works is <see cref="Upgrades.Fittings.Booster"/>.</summary>
        public bool S282Booster { get; private set; }
        public bool UnlistedEngines { get; private set; }
        /// <summary>
        /// Whether an S282 can be built as an oil burner: with the realistic
        /// oil burners on, unless its conversion is never fitted. Whether one
        /// is converted is <see cref="Sim.StockOilConversion.IsOil"/>, decided as
        /// it is built.
        /// </summary>
        public bool S282OilBurner { get; private set; }
        public bool S060OilBurner { get; private set; }

        /// <summary>
        /// This session with each S282 retrofit that <paramref name="wanted"/> builds built from now on as well: its
        /// stoker, feed pump, booster and oil conversion. One is never taken out of the session mid-game: switched to
        /// Never fitted, it is no longer fitted to any engine (<see cref="Upgrades.Fittings"/>), as one not bought.
        /// </summary>
        internal Session WithS282Retrofits(Session wanted)
        {
            var next = (Session)MemberwiseClone();
            next.RetrofitS282Stoker |= wanted.RetrofitS282Stoker;
            next.S282FeedPump |= wanted.S282FeedPump && RealisticInjectors;
            next.S282Booster |= wanted.S282Booster;
            next.S282OilBurner |= wanted.S282OilBurner && RealisticOilBurners;
            next.S060OilBurner |= wanted.S060OilBurner && RealisticOilBurners;
            return next;
        }

        /// <summary>Whether <paramref name="other"/> builds the same S282 retrofits.</summary>
        internal bool SameS282Retrofits(Session other) =>
            RetrofitS282Stoker == other.RetrofitS282Stoker && S282FeedPump == other.S282FeedPump
            && S282Booster == other.S282Booster && S282OilBurner == other.S282OilBurner
            && S060OilBurner == other.S060OilBurner;

        /// <summary>
        /// Whether every shed water stand is a repair stand, with hot water and
        /// the plant's steam, not only each roundhouse's repair stall's (tracker
        /// #182). Shared from the host, so every player's stands are the same.
        /// </summary>
        public bool HotWaterStands { get; private set; }

        public SessionFlags ToFlags()
        {
            var flags = SessionFlags.None;
            if (RealisticFireboxes) flags |= SessionFlags.RealisticFireboxes;
            if (RealisticInjectors) flags |= SessionFlags.RealisticInjectors;
            if (InjectorSteamValves) flags |= SessionFlags.InjectorSteamValves;
            if (FusiblePlugs) flags |= SessionFlags.FusiblePlugs;
            if (RetrofitS282Stoker) flags |= SessionFlags.RetrofitS282Stoker;
            if (StokerJams) flags |= SessionFlags.StokerJams;
            if (S282FeedPump) flags |= SessionFlags.S282FeedPump;
            if (S282Booster) flags |= SessionFlags.S282Booster;
            if (S282OilBurner) flags |= SessionFlags.S282OilBurner;
            if (S060OilBurner) flags |= SessionFlags.S060OilBurner;
            if (FitBoosters) flags |= SessionFlags.FitBoosters;
            if (FitFeedPumps) flags |= SessionFlags.FitFeedPumps;
            if (RealisticOilBurners) flags |= SessionFlags.RealisticOilBurners;
            if (UnlistedEngines) flags |= SessionFlags.UnlistedEngines;
            if (HotWaterStands) flags |= SessionFlags.HotWaterStands;
            return HostGameplaySettings.NormalizeSession(flags);
        }

        public HostGameplaySettings CaptureHostGameplay(Settings settings)
        {
            var live = LiveSettingsFlags.None;
            if (CorePatches.Cylinders && (settings == null || settings.RealisticCylinders)) live |= LiveSettingsFlags.RealisticCylinders;
            if (settings == null || settings.CabooseStove) live |= LiveSettingsFlags.CabooseStove;
            if (settings == null || settings.StartupShovelBoost) live |= LiveSettingsFlags.StartupShovelBoost;
            if (settings == null || settings.AutomaticFireDoor != Upgrades.UpgradeRule.NeverFitted) live |= LiveSettingsFlags.PrototypeAutoFireDoor;
            var shovelful = settings != null ? settings.Shovelful : Settings.DefaultShovelful;
            return new HostGameplaySettings(ToFlags(), live, shovelful);
        }

        public static Session FromHost(HostGameplaySettings host, Session ownSession) => new Session
        {
            RealisticFireboxes = host.RealisticFireboxes && CorePatches.Fireboxes,
            PreferRealisticSmoke = ownSession == null || ownSession.PreferRealisticSmoke,
            RealisticSmoke = host.RealisticFireboxes && CorePatches.Fireboxes && (ownSession == null || ownSession.PreferRealisticSmoke),
            CustomSmokeEffects = ownSession == null || ownSession.CustomSmokeEffects,
            RealisticInjectors = host.RealisticInjectors && CorePatches.Injectors,
            InjectorSteamValves = host.InjectorSteamValves && CorePatches.Injectors,
            FusiblePlugs = host.FusiblePlugs,
            RealisticOilBurners = host.RealisticOilBurners && CorePatches.OilBurners,
            FitBoosters = host.FitBoosters,
            FitFeedPumps = host.FitFeedPumps,
            RetrofitS282Stoker = host.RetrofitS282Stoker,
            StokerJams = host.StokerJams,
            S282FeedPump = host.S282FeedPump && CorePatches.Injectors,
            S282Booster = host.S282Booster,
            UnlistedEngines = host.UnlistedEngines,
            S282OilBurner = host.S282OilBurner && CorePatches.OilBurners,
            S060OilBurner = host.S060OilBurner && CorePatches.OilBurners,
            HotWaterStands = host.HotWaterStands,
        };

        public static Session From(Settings settings) => new Session
        {
            RealisticFireboxes = settings.ReplaceStockFireboxes && CorePatches.Fireboxes,
            PreferRealisticSmoke = settings.RealisticSmoke,
            RealisticSmoke = settings.ReplaceStockFireboxes && CorePatches.Fireboxes && settings.RealisticSmoke,
            CustomSmokeEffects = settings.CustomSmokeEffects,
            RealisticInjectors = settings.RealisticInjectors && CorePatches.Injectors,
            InjectorSteamValves = settings.RealisticInjectors && CorePatches.Injectors && settings.SeparateInjectorSteamValve,
            FusiblePlugs = settings.FusiblePlugs,
            RealisticOilBurners = settings.RealisticOilBurners && CorePatches.OilBurners,
            FitBoosters = settings.FitBoosters,
            FitFeedPumps = settings.FitFeedPumps,
            RetrofitS282Stoker = settings.S282Stoker != Upgrades.UpgradeRule.NeverFitted,
            StokerJams = settings.StokerJams,
            S282Booster = settings.S282Booster != Upgrades.UpgradeRule.NeverFitted,
            S282FeedPump = settings.RealisticInjectors && CorePatches.Injectors && settings.S282FeedPump != Upgrades.UpgradeRule.NeverFitted,
            UnlistedEngines = settings.UnlistedLocomotives,
            S282OilBurner = settings.RealisticOilBurners && CorePatches.OilBurners && settings.S282OilBurner != Upgrades.UpgradeRule.NeverFitted,
            S060OilBurner = settings.RealisticOilBurners && CorePatches.OilBurners && settings.S060OilBurner != Upgrades.UpgradeRule.NeverFitted,
            HotWaterStands = settings.HotWaterAtEveryStand,
        };
    }
}
