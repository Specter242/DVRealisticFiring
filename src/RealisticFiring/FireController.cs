using System.Linq;
using DV;
using LocoSim.Implementations;
using RealisticFiring.Core;
#if !PUBLIC_RELEASE
using RealisticFiring.Diagnostics;
#endif
using RealisticFiring.Sim;
using RealisticStackEffects;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring
{
    /// <summary>
    /// Unity-side controls for the loco the player is in: the grate-shake
    /// and hand-pump keybinds, the shed water hose's notices, the status log, the aim label and
    /// notices under the crosshair, and the debug overlay.
    /// </summary>
    internal sealed class FireController : MonoBehaviour
    {
        // Just below the crosshair, where the game's own prompts appear.
        private const float AimLabelOffset = 36f;

        // Notices sit a line below the aim label.
        private const float NoticeOffset = 66f;
        private const float NoticeTime = 4f;

        // The rocking lever takes a moment to work back and forth.
        private const float ShakeCooldown = 1.5f;

        private readonly FireOverlay overlay = new FireOverlay();
        private readonly FiremanPanel firemanPanel = new FiremanPanel();
        private float lastShakeTime = float.NegativeInfinity;
#if !PUBLIC_RELEASE
        private float lastStatusTime;
#endif
        private GUIStyle aimLabel;
        private string notice;
        private float noticeTime = float.NegativeInfinity;

        private static FireController instance;

        private void Awake() => instance = this;

        private void Start() => ShownUnits.Start();

        /// <summary>Shows a notice under the crosshair, and logs it.</summary>
        internal static void Announce(string text)
        {
            if (instance != null)
                instance.Notify(text);
            else
                Main.Mod?.Logger.Log(text);
        }

        /// <summary>Shows a notice under the crosshair for <paramref name="seconds"/>, unlogged: for a value the player is turning.</summary>
        internal static void Show(string text, float seconds)
        {
            if (instance != null)
                instance.Notify(text, seconds, log: false);
        }

#if !PUBLIC_RELEASE
        private void FixedUpdate() => PerfMeter.PhysicsStep();
#endif

        private bool toldFailedPatches;
        private bool toldAddOnProblem;

        private void Update()
        {
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Begin();
            Patches.HudUnits.RefreshIfChanged();
#endif
#if !PUBLIC_RELEASE
            PerfMeter.Frame();
            var start = PerfMeter.Start();
            if (Main.Settings.DumpUnderEngine)
            {
                // A bug hunt's tool must not stop the mod: its first failure is logged and it is switched off.
                try
                {
                    Diagnostics.UnderEngineDump.Tick();
                    if (Main.Settings.ProbeUnderEngine)
                        Diagnostics.UnderEngineDump.Probe();
                }
                catch (System.Exception e)
                {
                    Main.Settings.DumpUnderEngine = false;
                    Main.Mod.Logger.LogException("The under-engine dump failed and is off", e);
                }
            }
            if (Main.Settings.DumpItemIcons && PlayerManager.PlayerTransform != null)
            {
                Main.Settings.DumpItemIcons = false;
                try
                {
                    var folder = System.IO.Path.Combine(Main.Mod.Path, "icon-dump");
                    Notify($"{ItemIconDump.Dump(folder)} item icons written to {folder}");
                }
                catch (System.Exception e)
                {
                    Main.Mod.Logger.LogException("The item icon dump failed", e);
                }
            }
#endif
            // Once in a game: some of the mod's patches failed to apply.
            if (!toldFailedPatches && Main.FailedPatches.Count > 0 && PlayerManager.PlayerTransform != null)
            {
                toldFailedPatches = true;
                Notify($"Realistic Firing: {Main.FailedPatches.Count} of its patches failed to load (another mod or a game update?); " +
                       "some of it may misbehave. For a bug report, press Copy bug report in this mod's settings, on the General page");
            }
            if (!toldAddOnProblem && Net.AddOnProblem != null && PlayerManager.PlayerTransform != null)
            {
                toldAddOnProblem = true;
                Notify($"Realistic Firing: {Net.AddOnProblem}; in a multiplayer session its fires will not match the other players'. " +
                       "Reinstall the mod, or press Copy bug report in its settings, on the General page, and report it");
            }
            // Each on its own (audit 2026-11-09): under one roof, a throw in
            // the shed stands' update skipped the oil burner's cab and its
            // flareback every frame after.
            try
            {
                HandleKeys();
                FirstSteps();
            }
            catch (System.Exception e) { Faults.Report("the mod's keys", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the mod's keys");
#endif
            try { EngineerCalls.Update(); }
            catch (System.Exception e) { Faults.Report("the engineer's calls", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the engineer's calls");
#endif
            useGUILayout = NeedsGuiLayout;
            try { Sim.WatchOrder.Tick(); Sim.StandingEngines.Tell(); }
            catch (System.Exception e) { Faults.Report("the notice after a time skip", null, e); }
            try { Visuals.CabPreload.Update(); }
            catch (System.Exception e) { Faults.Report("the nearby engines' cabs", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the nearby engines' cabs");
#endif
            try { Sim.AutoFireDoorRig.Tick(); }
            catch (System.Exception e) { Faults.Report("the automatic fire door", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the automatic fire door");
#endif
            try { Visuals.S282TwoPersonCab.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the S282's two-person cab", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the S282's two-person cab");
#endif
            try { Visuals.StokerCab.EnsureBuilt(); }
            catch (System.Exception e) { Faults.Report("the stoker's cab controls", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the stoker's cab controls");
#endif
            try { Visuals.FeedPumpCab.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the feed pump's cab controls", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the feed pump's cab controls");
#endif
            try { Visuals.BoosterCab.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the booster's cab controls", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the booster's cab controls");
#endif
            try { Visuals.JetsCab.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the over-fire jets' valve in the cab", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the over-fire jets' valve in the cab");
#endif
            try { Visuals.DriftingValveCab.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the drifting valve in the cab", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the drifting valve in the cab");
#endif
#if !PUBLIC_RELEASE
            try
            {
                Diagnostics.ShedSurvey.TryRun();
                Diagnostics.ShedSurvey.ProbeRoofs();
            }
            catch (System.Exception e) { Faults.Report("the shed survey", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the shed survey");
#endif
#endif
            try { Visuals.EngineSteam.Update(); }
            catch (System.Exception e) { Faults.Report("the engine's steam", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the engine's steam");
#endif
            try { Visuals.EngineLeaks.Update(); }
            catch (System.Exception e) { Faults.Report("the leaks around the engine", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the leaks around the engine");
#endif
            try { Visuals.DriftSounds.Scan(); }
            catch (System.Exception e) { Faults.Report("the drifting fittings' sounds", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the drifting fittings' sounds");
#endif
            try { Shed.ShedStands.Update(); }
            catch (System.Exception e) { Faults.Report("the shed stands", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the shed stands");
#endif
            try { Visuals.OilBurnerCab.EnsureBuilt(); }
            catch (System.Exception e) { Faults.Report("the oil burner's cab controls", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the oil burner's cab controls");
#endif
            try { Visuals.S282OilTender.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the S282's oil tender", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the S282's oil tender");
#endif
            try { Visuals.S282SecondAirPump.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the S282's second air pump", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the S282's second air pump");
#endif
            try { Visuals.S282OilCab.EnsureFitted(); }
            catch (System.Exception e) { Faults.Report("the S282's oil burner cab", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the S282's oil burner cab");
#endif
            try { Upgrades.StockLiveConversion.Tick(); }
            catch (System.Exception e) { Faults.Report("the S282's conversion where it stands", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the S282's conversion where it stands");
#endif
            try { Visuals.OilFlareback.Update(); }
            catch (System.Exception e) { Faults.Report("the oil flareback", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the oil flareback");
#endif
            try { Visuals.JetBlowback.Update(); }
            catch (System.Exception e) { Faults.Report("the jets' blowback", null, e); }
#if !PUBLIC_RELEASE
            Diagnostics.SlowStep.Mark("the jets' blowback");
#endif
            Visuals.CabPreload.EndOfUpdate();
#if !PUBLIC_RELEASE
            PerfMeter.Stop(PerfSection.Controller, start);
#endif
        }

        private void HandleKeys()
        {
            var settings = Main.Settings;
            if (settings.GiveFiringManual)
            {
                settings.GiveFiringManual = false;
                Notify(EquipmentActions.Run(EquipmentActions.Manual));
            }
            if (settings.GiveFiringChecklists)
            {
                settings.GiveFiringChecklists = false;
                Notify(EquipmentActions.Run(EquipmentActions.Checklists));
            }
            if (settings.ShowAddedControls)
            {
                settings.ShowAddedControls = false;
                Notify(Visuals.CabControlSpotlight.Toggle(PlayerManager.Car));
            }
            if (settings.GiveFiringTablet)
            {
                settings.GiveFiringTablet = false;
                // Merged into the Comms Tablet, the firing tablet is retired: its pages are an app there.
                Notify(CommsTabletLink.Merged ? CommsTabletLink.RetiredNotice
                    : Net.ItemsRemote ? "In multiplayer, buy the firing tablet at a gadget shop, beside the clinometer" : Items.FiringTablet.GiveToPlayer());
            }
            // The equipment, as the Comms Tablet's Settings app gives it too (EquipmentActions).
            if (settings.GiveWoodCrate)
            {
                settings.GiveWoodCrate = false;
                Notify(EquipmentActions.Run(EquipmentActions.WoodCrate));
            }
            if (settings.GiveRagTin)
            {
                settings.GiveRagTin = false;
                Notify(EquipmentActions.Run(EquipmentActions.RagTin));
            }
            if (settings.GiveFireIron)
            {
                settings.GiveFireIron = false;
                Notify(EquipmentActions.Run(EquipmentActions.FireIron));
            }
            if (settings.RenewBoilerNow)
            {
                settings.RenewBoilerNow = false;
                Notify(EquipmentActions.Run(EquipmentActions.Renew));
            }
            if (!HudPolicy.Hidden && settings.ToggleOverlayKey.Down())
                FireOverlay.Step(settings);
            if (Pressed(settings.ShowControlsKey))
                Notify(Visuals.CabControlSpotlight.Toggle(PlayerManager.Car));
#if !PUBLIC_RELEASE
            if (settings.PlumeTestBedEnabled && settings.DevPlumeTestBedKey.Down())
                PlumeTestBed.Toggle();
            if (settings.SeatingBenchEnabled && settings.DevSeatingKey.Down())
                Visuals.SeatingBench.Toggle();
#endif

            var withFireman = FiremanRig.TryGetTended(PlayerManager.Car, out _);
            if (!HudPolicy.Hidden && settings.FiremanKey.Down())
            {
                if (withFireman)
                    firemanPanel.Toggle();
                else
                    Notify("No fireman here: board a coal-fired steam loco");
            }
            if (!withFireman)
                firemanPanel.SetOpen(false);
            FiremanKeys(settings);

            if (settings.ShakeGrateKey.Down() && TimeUtil.IsFlowing && !Typing()
                && FireboxRegistry.TryGetTended(PlayerManager.Car, out var firebox)
                && Time.time - lastShakeTime >= ShakeCooldown)
            {
                lastShakeTime = Time.time;
                var ashBefore = firebox.Model.AshMass;
                firebox.ShakeGrate();
#if !PUBLIC_RELEASE
                if (settings.LogCoalDeliveries)
                    Main.Mod.Logger.Log($"{firebox.Car.ID}: grate shaken, ash {ashBefore:F2} -> {firebox.Model.AshMass:F2} kg");
#endif
            }

            // The hand pump works while its key is held; not while paused, typing, or before a game is loaded.
            var pumpHeld = settings.HandPumpKey.Pressed() && TimeUtil.IsFlowing && !Typing() && PlayerManager.PlayerTransform != null;
            if (!pumpHeld)
                pumpTold = false;
            if (InjectorRig.TryGetTended(PlayerManager.Car, out var rig))
                UpdateFilling(rig, pumpHeld);
            else
            {
                LetGoOfPump(null);
                TellPump(pumpHeld ? HandPumpStop.NotAboard : HandPumpStop.None, false);
            }
            // The water hose is worked from the ground, at its stand's valve:
            // the engine tended, or else the nearest with a hose in.
            var hoseCar = rig == null && PlayerManager.PlayerTransform != null
                ? Shed.ShedConnections.WaterLineNear(PlayerManager.PlayerTransform.position, HoseNoticesWithin)
                : null;
            WatchHose(rig ?? (InjectorRig.TryGet(hoseCar, out var near) ? near : null));
            if (RealisticOilFirebox.TryGetTended(PlayerManager.Car, out var oil))
            {
                AnnounceFireUp(oil);
            }
        }

        private string lastFireUpStep;
        private float fireUpCheckTime;

        private void AnnounceFireUp(RealisticOilFirebox oil)
        {
            if (Time.time - fireUpCheckTime < 1f)
                return;
            fireUpCheckTime = Time.time;
            // The step, not its live figures, so a changing count does not
            // repeat it; lit with the lighter, the same step says so again.
            var reading = ReadOil(oil);
            var advice = FiringAdvice.ForOil(reading, Readout);
            var step = FireUpStep(reading, advice);
            if (step != null && step != lastFireUpStep)
                Notify(advice.Text);
            lastFireUpStep = step;
        }

        /// <summary>
        /// What the fire-up notices say again only when it changes: a lighting
        /// step, or a running engine's fire gone out that wants acting on; null
        /// for neither, such as a fire shut off on purpose.
        /// </summary>
        internal static string FireUpStep(OilReading reading, Advice advice)
        {
            if (advice.LightingStep > 0)
                return $"{advice.LightingStep}{advice.Level}";
            var state = FiringAdvice.Out(reading);
            return state != OilOut.Lit && state != OilOut.Cold && advice.Level == AdviceLevel.Act ? state.ToString() : null;
        }

 internal static string ToggleSteamLine(RealisticOilFirebox oil) =>
            "The shed's steam comes by a stand's blower line: plug it into the fitting on the smokebox and open the stand's valve";

        // Whether the keyboard is in a text field (a chat box, a name): its
        // letters are not the grate's and the pump's keys then.
        // The fireman's orders by key (Settings.FiremanOffKey and on), bound by the player: the same orders as the F7
        // window's plates, sent to the host from a guest, with a notice.
        private void FiremanKeys(Settings settings)
        {
            FiremanMode? mode = Pressed(settings.FiremanOffKey) ? FiremanMode.Off
                : Pressed(settings.FiremanKeepAliveKey) ? FiremanMode.KeepAlive
                : Pressed(settings.FiremanShuntingKey) ? FiremanMode.Shunting
                : Pressed(settings.FiremanRoadKey) ? FiremanMode.Road
                : (FiremanMode?)null;
            var next = mode == null && Pressed(settings.FiremanNextKey);
            FiremanCall? call = Pressed(settings.FiremanHeavyAheadKey) ? FiremanCall.HeavyAhead
                : Pressed(settings.FiremanEasingOffKey) ? FiremanCall.EasingOff : (FiremanCall?)null;
            if (mode == null && !next && call == null)
                return;
            if (!FiremanRig.TryGetTended(PlayerManager.Car, out var rig))
            {
                Notify("No fireman here: board a coal-fired steam loco");
                return;
            }
            if (next)
                mode = FiremanOrders.Next(FiremanOrders.ModeOf(rig));
            if (mode is FiremanMode order)
            {
                FiremanOrders.Order(rig, order);
                Notify($"Fireman: {FiremanOrders.Said(order)}");
            }
            if (call is FiremanCall said)
            {
                FiremanOrders.Call(rig, said);
                Notify(FiremanOrders.CallActive(rig, said) ? $"Fireman: {FiremanOrders.Said(said)}" : $"Fireman: {FiremanOrders.Said(said)} called off");
            }
        }

        // A bound key pressed, not while typing in a text field.
        private static bool Pressed(UnityModManagerNet.KeyBinding key) => key != null && key.keyCode != KeyCode.None && key.Down() && !Typing();

        private static bool Typing()
        {
            if (GUIUtility.keyboardControl != 0)
                return true;
            var events = UnityEngine.EventSystems.EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            return selected != null && (selected.GetComponent<TMPro.TMP_InputField>() != null
                                        || selected.GetComponent<UnityEngine.UI.InputField>() != null);
        }

        // The hand pump works while its key is held, on the loco being tended:
        // leaving it, or turning to another, lets go (audit 2026-10-10). The
        // shed's water hose fills by its stand's valve; its notices follow
        // the rig's reading, the host's on a client.
        private void UpdateFilling(InjectorRig rig, bool pumping)
        {
            if (Net.Follows(rig.Car))
            {
                LetGoOfLocalPump();
                PumpRemotely(pumping ? rig.Car : null);
                return;
            }
            LetGoOfPump(rig);
            rig.HandPumping = pumping;
            pumpedRig = pumping ? rig : null;
            TellPump(pumping ? rig.HandPumpStop : HandPumpStop.None, rig.OwnTanks);
        }

        // Whether this press of the hand pump's key has been told why it does nothing.
        private bool pumpTold;

        // Says why the held hand pump puts no water in, once a press (a Nexus
        // report, audit 2026-11-21: it "just.. Doesn't wanna cooperate", with
        // only too much pressure ever said).
        private void TellPump(HandPumpStop stop, bool ownTanks)
        {
            if (stop == HandPumpStop.None || pumpTold)
                return;
            pumpTold = true;
            Notify(HandPump.Notice(stop, Gauge(InjectorRig.HandPumpMaxPressure), ownTanks, Readout));
        }

        private InjectorRig hoseRig;
        private bool hoseWasFilling;
        private bool wasSteaming;
        private bool wasFull;

        // A player this near an engine's water connection, m, is told of its hose.
        private const float HoseNoticesWithin = 20f;

        // Says when the watched engine's water hose starts and stops filling.
        private void WatchHose(InjectorRig rig)
        {
            if (rig != hoseRig)
            {
                hoseRig = rig;
                hoseWasFilling = rig != null && rig.HoseFilling;
                wasSteaming = rig != null && rig.Steaming;
                wasFull = rig != null && rig.SteamFull;
                rig?.TakeWashedOut();
                return;
            }
            if (rig == null)
                return;
            WatchDirectSteam(rig);
            var washed = rig.TakeWashedOut();
            if (rig.HoseFilling == hoseWasFilling)
            {
                if (washed)
                    Notify("Water hose: boiler washed out and filled with fresh water; it is full to the top of the glass");
                return;
            }
            hoseWasFilling = rig.HoseFilling;
            if (rig.HoseFilling)
                Notify(washed ? "Water hose: boiler washed out, filling it with fresh water" : "Water hose filling the boiler");
            else if (rig.HoseIn && rig.HoseOpening > 0f)
                Notify(rig.BoilerPressure > InjectorRig.HoseMaxPressure
                    ? $"Water hose stopped: the boiler has pressure; a hose fills only a cold boiler, under about {Readout.Pressure(InjectorRig.HoseMaxGauge)}"
                    : "Water hose stopped: the boiler is full to the top of the glass; shut the stand's valve");
        }

        // Says when a repair stand's steam starts into the boiler, and when
        // the boiler stands at the plant's pressure.
        private void WatchDirectSteam(InjectorRig rig)
        {
            if (rig.SteamFull != wasFull)
            {
                wasFull = rig.SteamFull;
                if (rig.SteamFull)
                    Notify("Direct steam held off: the steam's water has filled the boiler; blow it down to let more steam in");
            }
            if (rig.Steaming == wasSteaming)
                return;
            wasSteaming = rig.Steaming;
            if (rig.Steaming)
                Notify($"Direct steam: the plant's steam into the boiler, up to its {Readout.Pressure(InjectorRig.PlantGauge)}; its water raises the glass");
            else if (!rig.SteamFull && rig.HoseIn && rig.HoseSteam > 0f && rig.BoilerPressure >= InjectorRig.PlantPressure - 0.2f)
                Notify($"Direct steam: the boiler stands at the plant's {Readout.Pressure(InjectorRig.PlantGauge)}; light the fire, shut the valve, and take the hose off");
        }

        private InjectorRig pumpedRig;
        private TrainCar remotePumpCar;

 internal static void PumpAgain(TrainCar car)
        {
            if (instance != null && car != null && instance.remotePumpCar == car)
                Net.TrySend(car, FireAction.HandPumpOn);
        }

        private void LetGoOfLocalPump()
        {
            if (pumpedRig == null)
                return;
            pumpedRig.HandPumping = false;
            pumpedRig = null;
        }

        // Lets go of the hand pump on any loco but this one: one another game
        // simulates, by a request, and one simulated here.
        private void LetGoOfPump(InjectorRig keep)
        {
            if (remotePumpCar != null && (keep == null || keep.Car != remotePumpCar))
                PumpRemotely(null);
            if (pumpedRig != null && pumpedRig != keep)
            {
                pumpedRig.HandPumping = false;
                pumpedRig = null;
            }
        }

        // On a loco another game simulates, that game fills the boiler: the hand
        // pump goes to it as a request for the loco pumped, and stops there,
        // wherever the player has gone since.
        private void PumpRemotely(TrainCar car)
        {
            if (car == remotePumpCar)
                return;
            if (remotePumpCar != null)
                Net.TrySend(remotePumpCar, FireAction.HandPumpOff);
            if (car != null)
                Net.TrySend(car, FireAction.HandPumpOn);
            remotePumpCar = car;
        }

 internal const string HydrantHint =
            "The shed's water comes by a stand's water hose: plug it into the connection low on the firebox and open the stand's valve";

        private void Notify(string text, float seconds = NoticeTime, bool log = true)
        {
            notice = text;
            noticeTime = Time.time;
            noticeFor = seconds;
            if (log)
                Main.Mod.Logger.Log(text);
        }

        private float noticeFor = NoticeTime;
        // Long enough to read: each comes once.
        private const float FirstFireTime = 15f;

        // Once, on the player's first of the mod's engines: how to light it,
        // in the overlay's own words for the settings and the water as they
        // stand, or where the next step is shown if it burns. Then once, as
        // that fire catches: the fireman (audit 2026-11-09: nothing on screen
        // said he existed; one notice then held all of it for 25 s).
        private void FirstSteps()
        {
            var settings = Main.Settings;
            if (settings.ToldFirstSteps && settings.ToldFiremanOffer || PlayerManager.Car == null || HudPolicy.Hidden)
                return;
            RealisticOilFirebox oil = null;
            if (!FireboxRegistry.TryGetTended(PlayerManager.Car, out var coal) && !RealisticOilFirebox.TryGetTended(PlayerManager.Car, out oil))
                return;
            var lit = coal != null ? FiringAdvice.Caught(coal.Model) : oil.Model.FireOn;
            if (settings.ToldFirstSteps && !lit)
                return;
            var vr = Visuals.CabControlSpotlight.IsVr();
            var merged = CommsTabletLink.Merged;
            var orders = FirstFire.Orders(KeyName(settings.FiremanKey), vr, merged);
            if (settings.ToldFirstSteps)
            {
                // Working already, he needs no introduction.
                if (!FiremanRig.TryGetTended(PlayerManager.Car, out var fireman) || fireman.Fireman.Mode == FiremanMode.Off)
                    Notify(FirstFire.Caught(orders), FirstFireTime);
                settings.ToldFiremanOffer = true;
            }
            else
            {
                string step = null;
                if (!lit)
                {
                    BoilerWaterRig.TryGet(coal != null ? coal.Car : oil.Car, out var water);
                    InjectorRig.TryGetTended(PlayerManager.Car, out var rig);
                    step = (coal != null ? FireOverlay.CoalAdvice(coal, rig, water) : FireOverlay.OilAdvice(ReadOil(oil), water)).Text;
                }
                Notify(FirstFire.First(lit, step, FirstFire.Overlay(KeyName(settings.ToggleOverlayKey), vr, merged), orders), FirstFireTime);
                settings.ToldFirstSteps = true;
                settings.ToldFiremanOffer = lit;
            }
            settings.Save(Main.Mod);
        }

        // A key as the notices name it, or null with none bound.
        private static string KeyName(UnityModManagerNet.KeyBinding key) =>
            key != null && key.keyCode != KeyCode.None ? key.keyCode.ToString() : null;

#if !PUBLIC_RELEASE
        private void LateUpdate()
        {
            var interval = Main.Settings.FireStatusLogInterval;
            if (interval <= 0 || Time.time - lastStatusTime < interval)
                return;
            lastStatusTime = Time.time;
#if !PUBLIC_RELEASE
            Main.Mod.Logger.Log($"Performance: {PerfMeter.Report()}");
#endif
            if (!FireboxRegistry.TryGetTended(PlayerManager.Car, out var firebox))
            {
                if (RealisticOilFirebox.TryGetTended(PlayerManager.Car, out var oil))
                    Main.Mod.Logger.Log($"{oil.Car.ID} oil status: fire {(oil.Model.FireOn ? "on" : "out")}; {DescribeOil(oil)}" +
                                        (DescribeBlower(oil.Car) is string oilBlower ? $"; {oilBlower}" : "") +
                                        (InjectorRig.TryGetTended(PlayerManager.Car, out var oilRig) ? $"; {Describe(oilRig)}" : "") +
                                        (DescribeCylinders(oil.Car) is string oilCylinders ? $"; {oilCylinders}" : "") +
                                        (FiremanRig.TryGet(oil.Car, out var oilFireman) && oilFireman.Fireman.Mode != FiremanMode.Off
                                            ? $"; fireman {oilFireman.Fireman.Mode}: {string.Join("; ", FiremanPanel.Describe(oilFireman))}, trim {oilFireman.Fireman.Trim:F2}"
                                            : ""));
                return;
            }

            var fire = firebox.Model;
            var zones = string.Join(" ", fire.Zones.Select(z => z.Coal.ToString("F0")));
            Main.Mod.Logger.Log(
                $"{firebox.Car.ID} status: fire {(fire.FireOn ? "on" : "out")}, heat {fire.Heat / 1e6f:F2} MW, " +
                $"{fire.HeatPerCoal / 1e6f:F1} MJ/kg, burning {fire.ConsumptionRate * 3600f:F0} kg/h, " +
                $"temp {fire.Temperature:F0} C, smoke {fire.SmokeDensity:P0}, bed air {fire.OxygenAvailability:P0}, " +
                $"draft {firebox.AirFlowIn:F2} kg/s (grate {fire.PrimaryAirFlow:F2}, door {fire.DoorAirFlow:F2} at {firebox.DoorOpening:P0}, " +
                $"excess {fire.ExcessAirFlow:F2}), coal {fire.CoalMass:F1} kg, ash {fire.AshMass:F2}, clinker {fire.ClinkerMass:F2}, " +
                $"ashpan {fire.Ashpan:F0} kg ({fire.AshpanFill:P0}), " +
                $"startup x{firebox.StartupMultiplier:F1}, stoked {firebox.TakeContinuousFeed():F1} kg, zones back-to-front [{zones}]" +
                (DescribeStoker(firebox) is string stoker ? $"; {stoker}" : "") +
                (DescribeBlower(firebox.Car) is string blower ? $"; {blower}" : "") +
                (InjectorRig.TryGetTended(PlayerManager.Car, out var rig) ? $"; {Describe(rig)}" : "") +
                (DescribeBooster(firebox.Car) is string booster ? $"; {booster}" : "") +
                (DescribeCylinders(firebox.Car) is string cylinders ? $"; {cylinders}" : "") +
                (FiremanRig.TryGet(firebox.Car, out var fireman) && fireman.Fireman.Mode != FiremanMode.Off
                    ? $"; fireman {fireman.Fireman.Mode}: {string.Join("; ", FiremanPanel.Describe(fireman))}, trim {fireman.Fireman.Trim:F2}"
                    : ""));
        }
#endif

        /// <summary>
        /// The blower, for the status log: its cab valve, the shed's blower
        /// line where one is in and its stand's valve, the steam at its nozzle
        /// and whose it is, and the damper; null without an exhaust.
        /// </summary>
        internal static string DescribeBlower(TrainCar car)
        {
            var flow = car != null && car.SimController != null ? car.SimController.SimulationFlow : null;
            var exhaust = flow?.OrderedSimComps.OfType<SteamExhaust>().FirstOrDefault();
            if (exhaust == null)
                return null;
            var text = $"blower valve {exhaust.blowerControl.Value:P0}";
            if (Shed.ShedConnections.LineIn(exhaust))
                text += $", shed's blower line in, its valve {Shed.ShedConnections.BlowerLine(exhaust):P0}";
            if (Sim.BlowerFit.TryGet(exhaust, out var draft))
            {
                var steam = Sim.BlowerFit.NozzleSteam(exhaust, draft, out var fromBoiler);
                text += $", {steam:F2} kg/s of steam at its nozzle" + (steam <= 0f ? "" : fromBoiler > 0f ? " (the boiler's)" : " (the shed's)");
            }
            return text + $", damper {exhaust.damperControl.Value:P0}";
        }

        /// <summary>The stoker's engine, feed, jets, and losses, for the status log and overlay; null without one.</summary>
        internal static string DescribeStoker(RealisticFirebox firebox)
        {
            if (!firebox.LastStoker.HasValue)
                return null;
            var flow = firebox.LastStoker.Value;
            return $"stoker engine {(flow.Jammed ? "JAMMED (reverse it to clear) " : "")}{firebox.StokerEngineSpeed:P0} ({flow.EnginePressure:F1} bar), " +
                   $"jets {flow.ManifoldPressure:F1} bar (front {flow.LeftFrontPressure:F1}/{flow.RightFrontPressure:F1}, " +
                   $"back {flow.LeftBackPressure:F1}/{flow.RightBackPressure:F1}, fines {flow.FinesPressure:F1}), " +
                   $"cinders {flow.CinderRate:F2} kg/s, steam {flow.SteamUsed:F2} kg/s";
        }

        /// <summary>The booster, for the status log and overlay, or null without one.</summary>
        internal static string DescribeBooster(TrainCar car)
        {
            if (!RealisticBooster.TryGet(car, out var booster) || !booster.Fitted)
                return null;
            var flow = booster.Flow;
            return $"booster {flow.State} ({Visuals.BoosterCab.Describe(flow, flow.State != BoosterState.CutOut)}), " +
                   $"{flow.Force / 4.44822f:F0} lb, {flow.InletPressure:F1} bar, {flow.CrankRpm:F0} rpm, " +
                   $"steam {flow.SteamUsed:F2} kg/s, warm {booster.Model.Warmth:P0}" +
                   (booster.Clashes > 0 ? $", {booster.Clashes} clashes" : "");
        }

        /// <summary>The cylinders' indicator diagram this tick, for the status log and overlay, or null without the realistic cylinders.</summary>
        internal static string DescribeCylinders(TrainCar car)
        {
            if (!EngineCylinders.TryGet(car, out var engine, out var cylinders))
                return null;
            var cycle = cylinders.Cycle;
            var events = cycle.Events;
            return $"cylinders: cutoff {events.Cutoff:P0} (release {events.Release:P0}, compression {events.Compression:P0}), " +
                   $"chest {Gauge(engine.steamChestPressureReadOut.Value):F1} bar, admitted {Gauge(cycle.Admission):F1}, " +
                   $"release {Gauge(cycle.ReleasePressure):F1}, back {Gauge(cycle.Back):F1}, mean {cycle.MeanEffectivePressure:F1} bar, " +
                   $"steam {engine.exhaustFlowReadOut.Value:F2} kg/s";
        }

        // Gauge pressure, bar over the atmosphere, from absolute.
        private static float Gauge(float bar) => bar - 1f;

        /// <summary>The oil fire, for the status log and overlay: lines separated by semicolons.</summary>
        /// <summary>
        /// How to light an oil fire with physical burning waste. Null while it burns.
        /// </summary>
        internal static string OilLightingHint(RealisticOilFirebox oil)
        {
            var advice = FiringAdvice.ForOil(ReadOil(oil));
            return advice.LightingStep > 0 ? advice.Text : null;
        }

        /// <summary>An oil fire and its engine as the next step reads them, for the overlay and the fire-up notices.</summary>
        internal static OilReading ReadOil(RealisticOilFirebox oil)
        {
            var fire = oil.Model;
            InjectorRig.TryGetTended(oil.Car, out var rig);
            BoilerWaterRig.TryGet(oil.Car, out var water);
            var superheaterHot = EngineSuperheater.TryGet(oil.Car, out var sh) && sh.SuperheaterCareActive && sh.Model.Overheating;
            var warmingTooFast = water != null && water.ThermalShockActive && water.ThermalShock.WarmingTooFast;
            var glassCheck = water != null && water.HasGlassCocks
                ? water.GlassChoke.Status(water.ImpuritiesActive, water.FoamingConcentrationNow, oil.BoilerPressure)
                : GlassCheck.Clear;
            return new OilReading
            {
                FireOn = fire.FireOn,
                Vapor = fire.Vapor,
                PooledOil = fire.PooledOil,
                OnSteamLine = fire.OnSteamLine,
                SteamLineOpening = oil.SteamLineOpening,
                BoilerPressure = oil.BoilerPressure,
                OilTemperature = fire.OilTemperature,
                Torch = fire.Torch,
                BrickTemperature = fire.BrickTemperature,
                StackSmoke = fire.StackSmoke,
                FlueSoot = fire.FlueSoot,
                BlowerOn = Blower(oil.Car) > 0.05f,
                AtomizerOpen = oil.AtomizerValve > 0.01f,
                FiringValve = oil.Feed != null ? oil.Feed.FiringValve : 0f,
                FeedRate = fire.FeedRate,
                Atomizing = fire.Atomizing,
                DoorOpening = oil.DoorOpening,
                FiremanActive = oil.Fireman != null && oil.Fireman.Fireman.Mode != FiremanMode.Off,
                StandNearby = oil.StandReaches,
                GlassLevel = rig != null ? Visuals.GaugeGlass.Read(rig) : 1f,
                GlassCheck = glassCheck,
                Injectors = FireOverlay.Injectors(rig),
                WaterComingIn = FireOverlay.WaterComingIn(rig),
                BoilerWarmingTooFast = warmingTooFast,
                SuperheaterHot = superheaterHot,
                DriftingValve = DriftingFittings.Valve(oil.Car),
            };
        }

        // The blower valve, 0 to 1, from the engine's exhaust.
        private static float Blower(TrainCar car)
        {
            var flow = car != null && car.SimController != null ? car.SimController.SimulationFlow : null;
            var exhaust = flow?.OrderedSimComps.OfType<SteamExhaust>().FirstOrDefault();
            return exhaust != null ? exhaust.blowerControl.Value : 0f;
        }

        internal static string DescribeOil(RealisticOilFirebox oil)
        {
            var fire = oil.Model;
            var stack = !fire.FireOn ? (fire.Vapor > 0.05f ? "white vapor" : "clear")
                : fire.StackSmoke >= 0.6f ? "black" : fire.StackSmoke >= 0.3f ? "grey smoke"
                : fire.StackSmoke >= 0.08f ? "light haze" : "clear (too much air)";
            return $"Heat {fire.Heat / 1e6f:F2} MW ({fire.Heat / fire.Parameters.MaxHeatOutput:P0} of max), oil {fire.FeedRate:F2} kg/s " +
                   $"(firing valve {(oil.Feed != null ? oil.Feed.FiringValve : 0f) * 100f:0.#} %), burning {fire.BurnRate:F2} kg/s; " +
                   $"atomizer {oil.AtomizerValve * 100f:0.#} %: {fire.Atomizing:F1}× the oil's need" + (fire.Drumming > 0f ? $", drumming {fire.Drumming:P0}" : "") +
                   $", {fire.AtomizerSteam:F2} kg/s of steam; " +
                   $"draft {oil.AirFlowIn:F2} kg/s, {fire.ExcessAir:F1}× the air the oil needs, stack {stack}, soot {fire.SootDensity:P0}" +
                   (ChimneyPlume.TryGetMaxPlumeTop(oil.Car, out var plumeTop) ? $", plume top {plumeTop:F0} m" : "") + "; " +
                   $"brick {fire.BrickTemperature:F0} C, firebox {fire.Temperature:F0} C, door {oil.DoorOpening:P0}; " +
                   $"oil {fire.OilTemperature:F0} C ({fire.OilTemperature * 9f / 5f + 32f:F0} F), heater {oil.HeaterValve:P0}" +
                   (oil.SteamLineOpening > 0f
                       ? (fire.OnSteamLine ? $", on the shed's steam line ({oil.SteamLineOpening:P0})" : ", shed's steam line open (the boiler's own steam is stronger)")
                       : "") + "; " +
                   $"flues {fire.FlueSoot:P0} sooted" + (fire.FlueSoot > 0.3f ? " (sand them)" : "") +
                   (fire.Vapor > 0.01f || fire.PooledOil > 0.01f
                       ? $"; vapor {fire.Vapor:F2} kg, pooled oil {fire.PooledOil:F2} kg" + (fire.Vapor + fire.PooledOil > OilFire.SafeToLight ? " (too much to light: the blower clears vapor, pooled oil drains)" : " (lights safely)")
                       : "") +
                   $"; flue sand in its scoop {(Items.SandScoop.Of(oil.Car) is Items.SandScoopUse scoop ? scoop.Load : 0f):F1} kg";
        }

        /// <summary>The injector and boiler filling, for the status log and overlay.</summary>
        internal static string Describe(InjectorRig rig)
        {
            var injector = string.Join("; ", rig.Circuits.Select(c =>
                (string.IsNullOrEmpty(c.Name) ? "" : c.Name + " ") + DescribeInjector(c, rig.BoilerPressure)));
            var filling = rig.HoseFilling ? $", {(rig.HoseHot ? "hot " : "")}water hose {rig.FillRate:F1} kg/s (valve {rig.HoseOpening:P0})"
                : rig.HoseIn ? $", {(rig.HoseHot ? "hot " : "")}water hose in (valve {rig.HoseOpening:P0})"
                : rig.HandPumping ? $", hand pump {rig.FillRate:F1} kg/s" : "";
            if (rig.HoseIn && rig.HoseSteam > 0f)
                filling += $", direct steam {rig.SteamRate:F2} kg/s (valve {rig.HoseSteam:P0})";
            if (rig.HoseIn && (rig.PlantWaterBilled > 0f || rig.PlantFuelBilled > 0f))
                filling += $", on the loco's fees {rig.PlantWaterBilled:F0} kg of the plant's water and {rig.PlantFuelBilled:F0} kg of its {rig.PlantFuelName}";
            var pump = rig.Pump != null ? $"; {Visuals.FeedPumpCab.Status(rig)}" : "";
            var water = BoilerWaterRig.TryGet(rig.Car, out var waterRig) ? $"; {DescribeWater(waterRig)}" : "";
            return $"boiler {rig.BoilerPressure:F1} bar, water {rig.WaterLevel:P0}, {injector}{filling}{pump}{water}";
        }

        /// <summary>The boiler water and its guard, for the status log and overlay.</summary>
        internal static string DescribeWater(BoilerWaterRig rig)
        {
            var water = rig.Water;
            var choke = rig.HasGlassCocks && rig.ImpuritiesActive && rig.GlassChoke.Choke > 0.01f ? $", glass choke {rig.GlassChoke.Choke:P0}" : "";
            var quality = rig.ImpuritiesActive
                ? $"water {rig.FoamingConcentrationNow:F0} ppm ({water.Concentration:F0} dissolved, sludge {water.SettledSludge:F2} kg settled), " +
                  $"foam {rig.FoamNow:P0}, glass {rig.GlassLevel:F2} over {rig.TrueLevel:F2} true{choke}, carryover {water.Carryover:P0}"
                : "water impurities off";
            var guard = rig.Plug != null
                ? rig.Plug.Melted ? $", fusible plug MELTED, blowing {rig.PlugVent:F2} kg/s" : $", fusible plug at {rig.Plug.CoreTemperature:F0} C"
                : rig.Alarm != null ? rig.Alarm.Sounding ? ", LOW-WATER ALARM" : ", low-water alarm quiet" : "";
            return quality + guard;
        }

        // Working spills this much or more, in kg/s, before it is worth saying.
        private const float WorkingSpill = 0.05f;

        private static string DescribeInjector(InjectorCircuit circuit, float pressure)
        {
            if (circuit.SteamValve == null)
                return DescribeLever(circuit, pressure);
            // Its own steam valve: say where both valves sit and what to do next.
            var flow = circuit.Flow;
            var valves = $"injector steam {InjectorValves.Position(circuit.SteamValve.Value)}"
                         + (circuit.FixedWater ? ", fixed lifting" : $", water {circuit.WaterValve.Value:P0}")
                         + (circuit.TenderValveShut ? ", tender valve shut" : "");
            switch (flow.State)
            {
                case InjectorState.Working:
                {
                    var working = $"{valves}: working, {flow.WaterIn:F1} kg/s at {flow.FeedTemperature:F0} C, steam {flow.SteamUsed:F2} kg/s";
                    if (circuit.SteamValve.Value < InjectorSpec.SteamFeedFrom)
                        return $"{working}: picked up, steam to Feed";
                    if (flow.Overflow < WorkingSpill)
                        return working;
                    var least = circuit.Injector.Spec.LeastShare(pressure);
                    return circuit.WaterValve?.Value < least
                        ? $"{working}, spilling {flow.Overflow:F1} kg/s: open the water valve past {least:P0} to feed without waste"
                        : $"{working}, spilling {flow.Overflow:F1} kg/s: the boiler is full";
                }
                case InjectorState.Off:
                    return flow.Overflow > 0f ? $"{valves}: off, water running out of the overflow ({flow.Overflow:F1} kg/s): steam to Prime, or shut the water" : $"{valves}: off";
                case InjectorState.NoWater when circuit.TenderValveShut:
                    return $"{valves}: NO WATER, steam blowing at the overflow: open the tender water valve";
                case InjectorState.NoWater:
                    return circuit.WaterValve?.Value <= InjectorSpec.OpenThreshold
                        ? $"{valves}: NO WATER, steam blowing at the overflow: open the water valve first"
                        : $"{valves}: NO WATER (tender dry)";
                default:
                    return $"{valves}: " + DescribeLever(circuit, pressure).Replace("injector ", "")
                        .Replace("hold it cracked to cool it", "hold the steam at Prime to cool it")
                        .Replace("shut it, then crack it until it primes", "steam Off, then Prime until it picks up");
            }
        }

        private static string DescribeLever(InjectorCircuit circuit, float pressure)
        {
            var flow = circuit.Flow;
            var spill = $"spilling {flow.Overflow:F1} kg/s water, {flow.OverflowSteam:F1} kg/s steam";
            var heat = $"{flow.InjectorTemperature:F0} C, takes below {flow.RestartLimit:F0} C";
            switch (flow.State)
            {
                case InjectorState.Working:
                {
                    var working = $"injector working, {flow.WaterIn:F1} kg/s at {flow.FeedTemperature:F0} C, steam {flow.SteamUsed:F2} kg/s";
                    if (flow.Overflow < WorkingSpill)
                        return working;
                    var least = circuit.Injector.Spec.LeastShare(pressure);
                    return circuit.Control.Value < least
                        ? $"{working}, {spill}: turned down too far, open it past {least:P0} to feed without waste"
                        : $"{working}, {spill}: the boiler is full";
                }
                case InjectorState.Priming:
                    return $"injector priming, {spill}";
                case InjectorState.Hot:
                    return $"injector HOT ({heat}; hold it cracked to cool it), {spill}";
                case InjectorState.LowPressure:
                    return $"injector waiting for pressure, {spill}";
                case InjectorState.NoWater:
                    return $"injector NO WATER (tender dry), {spill}";
                case InjectorState.Broken:
                    return $"injector BROKEN (shut it, then crack it until it primes; {heat}), {spill}";
                default:
                    return flow.InjectorTemperature > flow.RestartLimit ? $"injector off, hot ({heat})" : "injector off";
            }
        }

        // Unity's layout pass allocates for every script with an OnGUI, every
        // frame. Only the overlay and the fireman's open card are windows, which
        // need it; the notices and the fireman's status line draw directly.
#if PUBLIC_RELEASE
        private bool NeedsGuiLayout => Main.Settings.ShowOverlay || firemanPanel.Open;
#else
        // The development benches use GUILayout.
        private bool NeedsGuiLayout => true;
#endif

        private void OnGUI()
        {
#if !PUBLIC_RELEASE
            var start = PerfMeter.Start();
#endif
            DrawGui();
#if !PUBLIC_RELEASE
            PerfMeter.Stop(PerfSection.Gui, start);
#endif
        }

        private void DrawGui()
        {
#if !PUBLIC_RELEASE
            // A bug hunt's probe names what it hides, top middle (Diagnostics.UnderEngineDump).
            if (Main.Settings.DumpUnderEngine && Main.Settings.ProbeUnderEngine && Diagnostics.UnderEngineDump.Showing != null)
                GUI.Label(new Rect(Screen.width / 2f - 450f, 40f, 900f, 60f), Diagnostics.UnderEngineDump.Showing,
                    new GUIStyle(GUI.skin.box) { fontSize = 20, alignment = TextAnchor.MiddleCenter, wordWrap = true });
            // Promotional firebox captures can retain the normal overlay.
            if (PlumeCapture.Running || (Visuals.FireboxCapture.Running && !Visuals.FireboxCapture.ShowOverlay))
                return;
#endif
            if (notice != null && Time.time - noticeTime <= noticeFor)
                DrawLabel(notice, NoticeOffset, new Color(1f, 0.85f, 0.5f));
            if (HudPolicy.Hidden)
                return;
            Visuals.CabControlSpotlight.Draw();
            if (FiremanRig.TryGetTended(PlayerManager.Car, out var fireman))
                firemanPanel.Draw(fireman);
#if !PUBLIC_RELEASE
            PlumeTestBed.Draw();
            Visuals.SeatingBench.Draw();
#endif
            if (!FireboxRegistry.TryGetTended(PlayerManager.Car, out var firebox))
            {
                if (Main.Settings.ShowOverlay && RealisticOilFirebox.TryGetTended(PlayerManager.Car, out var oil))
                    overlay.DrawOil(oil);
                return;
            }
            if (Main.Settings.ShowOverlay)
                overlay.Draw(firebox, Time.time);
            if (Main.Settings.ShowAimLabel && firebox.HoverAim is DoorAimSample aim && aim.IsLiveAt(Time.time)
                && (!DoorAimRules.LabelNeedsOpenDoor(aim.Kind) || firebox.DoorOpening >= ShovelNonPhysicalCoal.REQUIRED_DOOR_OPENED_PERCENTAGE_NON_VR))
                DrawLabel(DoorAimRules.Label(aim.Kind) + (aim.Kind == DoorAimKind.Shovel && Time.time - Patches.StartupLoad.HoverAt < 0.5f ? Patches.StartupLoad.Hover : null)
                          + " → " + GrateLayout.Describe(aim.Zone), AimLabelOffset, new Color(0.55f, 0.8f, 1f));
            if (Main.Settings.ShowAimKeypad && firebox.HoverAim is DoorAimSample keypad && keypad.IsLiveAt(Time.time))
                AimKeypad.Draw(keypad);
        }

        private static readonly GUIContent LabelContent = new GUIContent();

        private void DrawLabel(string text, float offset, Color color)
        {
            aimLabel = aimLabel ?? new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                // A long notice wraps under the crosshair, where it ran off
                // both sides of a 1080p screen.
                wordWrap = true,
            };
            var width = Screen.width * 0.8f;
            LabelContent.text = text;
            var height = Mathf.Max(30f, aimLabel.CalcHeight(LabelContent, width));
            var area = new Rect((Screen.width - width) / 2f, Screen.height / 2f + offset, width, height);
            var shadow = new Rect(area.x + 1f, area.y + 1f, area.width, area.height);
            aimLabel.normal.textColor = Color.black;
            GUI.Label(shadow, text, aimLabel);
            aimLabel.normal.textColor = color;
            GUI.Label(area, text, aimLabel);
        }
    }
}
