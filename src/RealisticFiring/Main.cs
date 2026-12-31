using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticStackEffects;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityModManagerNet;

namespace RealisticFiring
{
    public static class Main
    {
        public static UnityModManager.ModEntry Mod { get; private set; }

        public static Settings Settings { get; internal set; }

        private static Session session;
        private static Session hostSession;
        private static HostGameplaySettings? hostSettings;
        private static float? hostScoopMass;

        /// <summary>The active session settings: the host's override while a multiplayer guest, else this game's own.</summary>
        internal static Session Session => hostSession ?? session ?? Session.From(Settings);

 internal static void FollowS282Retrofits()
        {
            if (session == null || hostSession != null || Settings == null || Net.InSession || Net.IsGuest)
                return;
            var next = session.WithS282Retrofits(Session.From(Settings));
            if (next.SameS282Retrofits(session))
                return;
            var added = new System.Collections.Generic.List<string>();
            if (next.RetrofitS282Stoker && !session.RetrofitS282Stoker) added.Add("stoker");
            if (next.S282FeedPump && !session.S282FeedPump) added.Add("feed pump");
            if (next.S282Booster && !session.S282Booster) added.Add("booster");
            if (next.S282OilBurner && !session.S282OilBurner) added.Add("S282 oil burner");
            if (next.S060OilBurner && !session.S060OilBurner) added.Add("S060 oil burner");
            session = next;
            Mod?.Logger.Log($"Newly available when engines are built: {string.Join(", ", added)}");
        }

        /// <summary>This player's own session settings (ignoring any active multiplayer host override).</summary>
        internal static Session OwnSession => session ?? Session.From(Settings);

        /// <summary>Whether a multiplayer host's gameplay settings are currently overriding this client's session.</summary>
        internal static bool HostOverridesActive => hostSettings.HasValue;

        /// <summary>The active host gameplay override, if any.</summary>
        internal static HostGameplaySettings? HostSettings => hostSettings;

        /// <summary>In-memory wheel pick while a multiplayer host override is active, so guest saved ScoopMass is untouched.</summary>
        internal static float? HostScoopMass => hostScoopMass;

        internal static void SetHostScoop(float scoopMass)
        {
            if (hostSettings.HasValue)
                hostScoopMass = scoopMass;
        }

        internal static bool EffectiveRealisticCylinders =>
            Patches.CorePatches.Cylinders && (hostSettings.HasValue ? hostSettings.Value.RealisticCylinders : Settings != null && Settings.RealisticCylinders);

        internal static bool EffectiveCabooseStove =>
            hostSettings.HasValue ? hostSettings.Value.CabooseStove : Settings == null || Settings.CabooseStove;

        internal static bool EffectiveStartupShovelBoost =>
            hostSettings.HasValue ? hostSettings.Value.StartupShovelBoost : Settings != null && Settings.StartupShovelBoost;

        internal static bool EffectivePrototypeAutoFireDoor =>
            hostSettings.HasValue
                ? hostSettings.Value.PrototypeAutoFireDoor
                : Settings == null || Settings.AutomaticFireDoor != Upgrades.UpgradeRule.NeverFitted;

        internal static float EffectiveShovelful =>
            hostSettings.HasValue ? hostSettings.Value.Shovelful : (Settings != null ? Settings.Shovelful : Settings.DefaultShovelful);

        /// <summary>
        /// Inherits the host's sim-shaping and live gameplay settings for this multiplayer session
        /// without modifying the player's own saved <see cref="Settings"/>.
        /// </summary>
        internal static void ApplyHostSession(HostGameplaySettings host)
        {
            // Keep the initial host session flags frozen once set in a session (the host's own Session is frozen at load),
            // while always updating the live gameplay settings.
            var next = hostSession != null
                ? new HostGameplaySettings(hostSession.ToFlags(), host.Live, host.Shovelful)
                : host;
            if (hostSettings.HasValue && Math.Abs(hostSettings.Value.Shovelful - next.Shovelful) >= 0.05f)
                hostScoopMass = null;
            hostSettings = next;
            if (hostSession == null)
            {
                hostSession = Session.FromHost(next, OwnSession);
                SyncSessionFlags();
            }
        }

        /// <summary>Restores the player's own session and gameplay settings when leaving a multiplayer session.</summary>
        internal static void ClearHostSession()
        {
            if (hostSession == null && !hostSettings.HasValue && !hostScoopMass.HasValue)
                return;
            hostSession = null;
            hostSettings = null;
            hostScoopMass = null;
            SyncSessionFlags();
        }

        private static void SyncSessionFlags()
        {
            var active = hostSession ?? session ?? (Settings != null ? Session.From(Settings) : null);
            if (active == null)
                return;
            ReplacementEnabled = active.RealisticFireboxes;
            RealisticSmokeEnabled = active.RealisticSmoke;
            RealisticInjectorsEnabled = active.RealisticInjectors;
        }

        /// <summary>
        /// Whether supported locos get the realistic firebox this session.
        /// Read once at load because sim graphs are built as cars spawn.
        /// </summary>
        public static bool ReplacementEnabled { get; private set; }

        /// <summary>
        /// Whether realistic fireboxes also drive their chimney smoke this
        /// session. Read once at load because smoke is set up as cars spawn.
        /// </summary>
        public static bool RealisticSmokeEnabled { get; private set; }

        /// <summary>
        /// Whether steam locos get the realistic injector this session. Read
        /// once at load because injectors are set up as cars spawn.
        /// </summary>
        public static bool RealisticInjectorsEnabled { get; private set; }

        /// <summary>The mod's patch classes that failed to apply this session, by name.</summary>
        internal static IReadOnlyList<string> FailedPatches { get; private set; } = new string[0];

        /// <summary>
        /// Applies each patch class on its own, as Harmony's PatchAll does,
        /// but goes on past one that fails (a game update, or another mod in
        /// the way), naming it to <paramref name="error"/>. PatchAll stops at
        /// the first that throws, leaving every class after it unpatched: the
        /// mod's firebox in place and the shovel's fixes for it not, which
        /// threw on every hover (a player's report with Remote Dispatch,
        /// 2026-10-17). Returns the classes that failed.
        /// </summary>
        internal static List<string> PatchEachClass(Harmony harmony, IEnumerable<Type> types, Action<string> error,
            ICollection<Type> unbound = null)
        {
            var failed = new List<string>();
            foreach (var type in types)
            {
                // Only classes Harmony would patch: Harmony 2.4.3 threw on two plain components
                // instead of passing over them, a false "patches failed" (a player's log, 2026-12-09).
                if (!type.IsDefined(typeof(HarmonyAttribute), false))
                    continue;
                // A patch class whose game fields are gone would throw on
                // every call of what it patches: it stays off.
                if (unbound != null && GameMembers.Within(type, unbound))
                {
                    if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0)
                    {
                        failed.Add(type.FullName);
                        error?.Invoke($"Patch {type.FullName} left off: the game no longer has a field it reads");
                    }
                    continue;
                }
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                }
                catch (Exception e)
                {
                    failed.Add(type.FullName);
                    error?.Invoke($"Patch {type.FullName} failed; the rest still load: {e.GetBaseException().GetType().Name}: {e.GetBaseException().Message}");
                }
            }
            return failed;
        }

        private static void Step(UnityModManager.ModEntry modEntry, string what, Action step)
        {
            try
            {
                step();
            }
            catch (Exception e)
            {
                modEntry.Logger.LogException($"Starting the {what} failed; the mod goes on without it", e);
            }
        }

        // Entry method named in Info.json. Patches stay applied until the game
        // restarts, so the mod has no OnToggle handler.
        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            Mod = modEntry;
            // Before anything is patched: with a field its simulation reads
            // gone from the game, the mod stays off whole and the game runs
            // stock, where it would have thrown in every engine's tick.
            var types = AccessTools.GetTypesFromAssembly(typeof(Main).Assembly);
            var unbound = GameMembers.Unbound(types);
            foreach (var pair in unbound)
                modEntry.Logger.Error($"{pair.Key.FullName} cannot read the game: {pair.Value}");
            var essential = unbound.Keys.Where(GameMembers.Essential).Select(t => t.Name).ToList();
            if (essential.Count > 0)
            {
                modEntry.Logger.Error($"Realistic Firing is off this session and the game runs stock: the game has changed under its simulation ({string.Join(", ", essential)}). " +
                                      "A game update is the likely cause; please check for a newer Realistic Firing.");
                return false;
            }
            Settings = UnityModManager.ModSettings.Load<Settings>(modEntry);
            var changed = Settings.MoveOldKeys();
            changed |= Settings.ApplyNewDefaults();
            if (changed)
                Settings.Save(modEntry);
            // The clinker tuning, and the upgrade rules noted so a later change refits.
            Settings.OnChange();
            Visuals.FiringStackHost.Install();
            Visuals.FiringChuffHost.Install();
#if !PUBLIC_RELEASE
            // The test bed's tuning only on a development setup (its key bound).
            if (Settings.PlumeTestBedEnabled)
                PlumeTestBed.Restore(Settings.PlumeTestBed);
#endif
            session = Session.From(Settings);
            modEntry.Logger.Log($"Settings changed: {BugReport.Changed(Settings)}");
            SyncSessionFlags();
            var settingsMenu = new SettingsMenu();
            modEntry.OnGUI = entry => settingsMenu.Draw(Settings, StackEffectsLink.HandedOff);
            modEntry.OnSaveGUI = entry => Settings.Save(entry);
            // Unity Mod Manager opens a mod's settings on its hotkey; sharing
            // the settings' binding keeps a rebind in effect at once.
            modEntry.Hotkey = Settings.OpenSettingsKey;

            var harmony = new Harmony(modEntry.Info.Id);
            FailedPatches = PatchEachClass(harmony, types, error => modEntry.Logger.Error(error), unbound.Keys);
            if (FailedPatches.Count > 0)
                modEntry.Logger.Error($"{FailedPatches.Count} of Realistic Firing's patches failed and the rest loaded: {string.Join(", ", FailedPatches)}. " +
                                      "Another mod, or a game update, may be in the way; please send this log with a bug report.");
            var stock = Patches.CorePatches.Note(FailedPatches);
            if (stock != null)
            {
                session = Session.From(Settings);
                SyncSessionFlags();
                modEntry.Logger.Error($"Left stock this session, as they can't work with only some of their patches: {stock}.");
            }
            Patches.TickGuard.Install(harmony, types, error => modEntry.Logger.Error(error));

            // The patches are in by now and stay in: each step after them on
            // its own, so one that fails leaves the mod with its controller,
            // keys, and notices, not marked failed with its patches live.
            // The controller first: it shows the notices.
            Step(modEntry, "controller", () =>
            {
                var host = new GameObject("RealisticFiring");
                Object.DontDestroyOnLoad(host);
                host.AddComponent<FireController>();
                host.AddComponent<Items.StartingSupplies>();
#if !PUBLIC_RELEASE
                // The developer's captures: development builds only.
                host.AddComponent<PlumeCapture>();
                host.AddComponent<Visuals.FireboxCapture>();
#endif
            });
            // Mapify can create kiosks before stations exist. Career Manager API can
            // throw in Awake before our postfix runs, but its tracker still starts.
            Step(modEntry, "Career Manager API", () => Upgrades.UpgradesCareerManagerApi.Hook());
            Step(modEntry, "multiplayer add-on", () => Net.TryStartAddOn(modEntry));
            Step(modEntry, "Stack Effects link", () => StackEffectsLink.TryStart(modEntry));
            Step(modEntry, "stereo keyword", StereoKeyword.Install);
            Step(modEntry, "note of other firemen", Sim.FiremanRig.NoteRivals);
            // Only cabs with our fire in them wear these.
            if (ReplacementEnabled)
                Step(modEntry, "model files", Visuals.ModelFiles.Preload);
            Step(modEntry, "maker fits", () => Sim.MakerFitRegistry.LoadFromModDirectory(modEntry.Path, modEntry.Logger.Log, modEntry.Logger.Warning));
            modEntry.Logger.Log(ReplacementEnabled
                ? $"Realistic fireboxes enabled for {string.Join(", ", FireboxRegistry.SupportedLiveries)}"
                : "Realistic fireboxes disabled; every loco keeps the stock firebox");
            return true;
        }
    }
}
