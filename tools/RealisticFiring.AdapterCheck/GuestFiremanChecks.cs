using System;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The tablet's Fireman page on a multiplayer guest (AUDIT-3, 2026-12-02):
    /// the host's fireman's targets and what he is at, mirrored, and the
    /// guest's own gauge; nothing of him before the host's word has come.
    /// </summary>
    internal static class GuestFiremanChecks
    {
        internal static void Run(SimGameParams gameParams, Action<bool, string> check)
        {
            var savedClient = Net.ClientCheck;
            var savedSender = Net.Sender;
            var savedSettings = Main.Settings;
            try
            {
                Main.Settings = new Settings();
                Net.ClientCheck = () => true;
                var orders = new System.Collections.Generic.List<(FireAction Action, float Value)>();
                Net.Sender = (car, action, zone, direction, value) => orders.Add((action, value));
                foreach (var oil in new[] { false, true })
                {
                    var rig = Rig(gameParams, oil);
                    var kind = oil ? "oil" : "coal";

                    // Ordered here, the host's first word on it not yet come.
                    rig.Fireman.Mode = FiremanMode.Road;
                    var early = FiremanPanel.ReadTablet(rig);
                    check(early.Rows.Count == 0 && early.Advice.Text.Contains("host's fireman"),
                        $"a guest's tablet shows none of the {kind} fireman's figures before the host's");

                    var host = oil ? new AutoOilFireman() : (AutoFiremanBase)new AutoFireman();
                    host.Mode = FiremanMode.Road;
                    host.Call = FiremanCall.HeavyAhead;
                    host.Mirror(new FiremanState
                    {
                        Oil = oil, CallLeft = 71f, PressureTarget = 14.4f, PlannedSteam = 3.7f, GlassTarget = 0.55f, BlowingDown = true,
                        CoalTarget = oil ? 0f : 321f, Raking = !oil, Stoking = !oil, Valve = oil ? 0.63f : 0f, LeastFire = oil ? 0.04f : 0f, StackBlack = oil,
                        SafetyValve = 15f, Solids = 2345f, Injector = InjectorState.Priming, HasStoker = !oil, StokerThrottle = 0.37f,
                        LeftFrontJet = 0.31f, RightFrontJet = 0.32f, LeftBackJet = 0.33f, RightBackJet = 0.34f, Atomizer = 0.28f, Heater = 0.19f,
                        Notices = (int)FiremanNotice.TenderWaterOut,
                    });
                    var data = ClientMirror.Capture(null, null, null, null, null, null, host, held: new[] { ("blower", 48f) });
                    ClientMirror.Apply(data, null, null, null, null, null, "tablet guest", null, rig.Fireman, onHeld: rig.MirrorHeld);
                    var card = FiremanPanel.ReadTablet(rig);
                    var rows = card.Rows.ToDictionary(r => r.Label, r => r.Value);
                    bool Has(string label, params string[] texts) => rows.TryGetValue(label, out var text) && texts.All(text.Contains);
                    var fire = oil
                        ? Has("Firing valve", "63%", "keeping 4%") && Has("Stack", "black") && Has("Atomizer", "28%") && Has("Oil", "heater 19%")
                        : Has("Fire", "wants 321 kg", "raking") && Has("Stoker", "37%", "31%/32%", "33%/34%");
                    check(fire && Has("Pressure", "9.2 bar", "holding 13.4", "lifts 14.0") && Has("Firing for", "3.7 kg/s") && Has("Feed", "injector priming", "blowing down")
                          && Has("Glass", "holding") && Has("Yours for now", "blower 48 s") && !rows.ContainsKey("Road")
                          && card.Advice.Text.Contains("tender is dry") && Math.Abs(rig.Fireman.CallLeft - 71f) < 0.01f,
                        $"a guest's tablet shows the host's {kind} fireman as he works, and the guest's own gauge ({string.Join("; ", card.Rows.Select(r => $"{r.Label}: {r.Value}"))})");

                    // A section that can't be read: nothing shown of him until one can.
                    var damaged = (byte[])data.Clone();
                    damaged[ClientMirror.HeaderSize + 3] = 200;
                    ClientMirror.Apply(damaged, null, null, null, null, null, "tablet guest", null, rig.Fireman, onHeld: rig.MirrorHeld);
                    var unread = FiremanPanel.ReadTablet(rig).Rows.Count == 0 && !rig.Fireman.HostHeard;
                    ClientMirror.Apply(data, null, null, null, null, null, "tablet guest", null, rig.Fireman, onHeld: rig.MirrorHeld);
                    check(unread && FiremanPanel.ReadTablet(rig).Rows.Count == card.Rows.Count, $"and nothing of the {kind} fireman after a word that can't be read, until the next that can");

                    // Its section says it is longer than what is left: cut short (including mid-header), or its length damaged.
                    var overrun = (byte[])data.Clone();
                    overrun[ClientMirror.HeaderSize + 1] = overrun[ClientMirror.HeaderSize + 2] = 250;
                    foreach (var cut in new[] { data.Take(data.Length - 1).ToArray(), data.Take(ClientMirror.HeaderSize + 3).ToArray(), data.Take(ClientMirror.HeaderSize + 2).ToArray(), data.Take(ClientMirror.HeaderSize + 1).ToArray(), overrun })
                    {
                        var heard = rig.Fireman.HostHeard && FiremanPanel.ReadTablet(rig).Rows.Count == card.Rows.Count;
                        ClientMirror.Apply(cut, null, null, null, null, null, "tablet guest", null, rig.Fireman, onHeld: rig.MirrorHeld);
                        var after = FiremanPanel.ReadTablet(rig);
                        check(heard && !rig.Fireman.HostHeard && after.Rows.Count == 0 && !after.Advice.Text.Contains("tender is dry") && !FiremanPanel.ReadLine(rig).Contains(" of "),
                            $"nor after a word of the {kind} fireman that runs past its end ({cut.Length} of {data.Length} bytes)");
                        ClientMirror.Apply(data, null, null, null, null, null, "tablet guest", null, rig.Fireman, onHeld: rig.MirrorHeld);
                    }

                    // Ordered off here, and on again before the host's next word.
                    orders.Clear();
                    var before = rig.Fireman.HostHeard;
                    FiremanOrders.Order(rig, FiremanMode.Off);
                    var off = !rig.Fireman.HostHeard && FiremanPanel.ReadTablet(rig).Rows.Count == 0 && !FiremanPanel.ReadLine(rig).Contains(" of ");
                    FiremanOrders.Order(rig, FiremanMode.Road);
                    var on = FiremanPanel.ReadTablet(rig);
                    check(before && off && !rig.Fireman.HostHeard && on.Rows.Count == 0 && on.Advice.Text.Contains("host's fireman") && !FiremanPanel.ReadLine(rig).Contains(" of ")
                          && orders.SequenceEqual(new[] { (FireAction.FiremanMode, (float)FiremanMode.Off), (FireAction.FiremanMode, (float)FiremanMode.Road) }),
                        $"a guest that orders the {kind} fireman off and on again shows nothing of him from before");
                    ClientMirror.Apply(data, null, null, null, null, null, "tablet guest", null, rig.Fireman, onHeld: rig.MirrorHeld);
                    check(rig.Fireman.HostHeard && FiremanPanel.ReadTablet(rig).Rows.Count == card.Rows.Count, $"and all of the {kind} fireman once the host's next word is here");

                    // Tending a starter fire, with no target worked out yet (the real coal fireman's own early return).
                    var cold = Rig(gameParams, oil);
                    cold.Fireman.Mode = FiremanMode.Road;
                    var coldEarly = FiremanPanel.ReadTablet(cold).Rows.Count == 0 && !cold.Fireman.HostHeard;
                    var tending = oil ? new AutoOilFireman() : (AutoFiremanBase)new AutoFireman();
                    tending.Mode = FiremanMode.Road;
                    var readings = new FiremanReadings { SafetyValve = 15f, Injector = InjectorState.LowPressure, Solids = 400f, HasStoker = !oil };
                    var actions = new FiremanActions { Atomizer = 0.4f, Heater = 0.2f };
                    if (tending is AutoFireman coalMan)
                    {
                        var starter = new RealisticFirebox(new FireboxDefinition { ID = "firebox", maxCoalCapacity = 450f, burnTime = 100f, efficiencyAtMaxCombustion = 0.6f }, null);
                        starter.SetGameParams(gameParams);
                        starter.Model.AddWood(2f, GrateZone.Front);
                        actions = coalMan.Step(0.02f, starter.Model, readings);
                    }
                    tending.Worked(readings, actions);
                    var section = tending.Snapshot();
                    ClientMirror.Apply(ClientMirror.Capture(null, null, null, null, null, null, tending, held: new[] { ("door", 12f) }),
                        null, null, null, null, null, "cold guest", null, cold.Fireman, onHeld: cold.MirrorHeld);
                    var coldCard = FiremanPanel.ReadTablet(cold);
                    var coldRows = coldCard.Rows.ToDictionary(r => r.Label, r => r.Value);
                    var line = FiremanPanel.ReadLine(cold);
                    bool Cold(string label, params string[] texts) => coldRows.TryGetValue(label, out var text) && texts.All(text.Contains);
                    check(coldEarly && section.PressureTarget == 0f && !coldRows.ContainsKey("Pressure") && !coldRows.Values.Any(v => v.Contains("holding 0.0"))
                          && Cold("Glass", "holding") && Cold("Feed", "injector waiting for pressure") && Cold("Firing for") && Cold("Yours for now", "door 12 s")
                          && (oil ? Cold("Firing valve") && Cold("Atomizer", "40%") : Cold("Fire") && Cold("Stoker", "shut"))
                          && line.StartsWith("9.2 bar · glass") && !line.Contains(" of "),
                        $"a guest's tablet shows the host's {kind} fireman tending a cold start, all but the pressure he has no target for yet ({string.Join("; ", coldCard.Rows.Select(r => $"{r.Label}: {r.Value}"))}; {line})");
                    // Off and ordered on again here, the host's word on that not yet come.
                    tending.Mode = FiremanMode.Off;
                    ClientMirror.Apply(ClientMirror.Capture(null, null, null, null, null, null, tending), null, null, null, null, null, "cold guest", null, cold.Fireman, onHeld: cold.MirrorHeld);
                    cold.Fireman.Mode = FiremanMode.Road;
                    check(FiremanPanel.ReadTablet(cold).Rows.Count == 0, $"and an order given here to the {kind} fireman shows nothing of him before the host's word on it");

                    host.Mode = FiremanMode.Off;
                    ClientMirror.Apply(ClientMirror.Capture(null, null, null, null, null, null, host), null, null, null, null, null, "tablet guest", null, rig.Fireman, onHeld: rig.MirrorHeld);
                    check(FiremanPanel.ReadTablet(rig).Rows.Count == 0 && rig.Held.Count == 0, $"and nothing of the {kind} fireman once the host's is off");
                }
                CheckHandover(gameParams, check);
            }
            finally
            {
                Net.ClientCheck = savedClient;
                Net.Sender = savedSender;
                Main.Settings = savedSettings;
            }
        }

        // The player has just taken a control, at a clock whose sum with the yield's time rounds up.
        private static void CheckHandover(SimGameParams gameParams, Action<bool, string> check)
        {
            const float clock = 4.1399970054626465f;
            Net.ClientCheck = () => false;
            var host = Rig(gameParams, false);
            var blower = new FiremanHand("blower", null, 1f);
            AccessTools.PropertySetter(typeof(FiremanHand), nameof(FiremanHand.YieldUntil)).Invoke(blower, new object[] { clock + FiremanHand.YieldTime });
            AccessTools.Field(typeof(FiremanRig), "blower").SetValue(host, blower);
            AccessTools.Field(typeof(FiremanRig), "clock").SetValue(host, clock);
            host.Fireman.Mode = FiremanMode.Shunting;
            host.Fireman.Call = FiremanCall.HeavyAhead;
            float raw = blower.YieldUntil - clock;
            var held = host.Held;
            (string Name, float Left)[] Heard(System.Collections.Generic.IReadOnlyList<(string Name, float Left)> sent, out AutoFireman guest)
            {
                System.Collections.Generic.IReadOnlyList<(string Name, float Left)> got = null;
                guest = new AutoFireman();
                ClientMirror.Apply(ClientMirror.Capture(null, null, null, null, null, null, host.Fireman, held: sent), null, null, null, null, null, "handover guest", null, guest, onHeld: h => got = h);
                return got?.ToArray();
            }
            var whole = Heard(held, out var man);
            // Whatever is given it, what is sent is in bounds.
            var given = Heard(new[] { ("blower", raw), ("damper", -1f), ("door", float.NaN), ("jets", float.PositiveInfinity) }, out _);
            check(raw > FiremanHand.YieldTime && held.Count == 1 && held[0].Left == FiremanHand.YieldTime
                  && whole != null && whole.SequenceEqual(new[] { ("blower", FiremanHand.YieldTime) }) && man.Mode == FiremanMode.Shunting && man.Call == FiremanCall.HeavyAhead && man.HostHeard
                  && given != null && given.Select(h => h.Left).SequenceEqual(new[] { FiremanHand.YieldTime, 0f, 0f, FiremanHand.YieldTime }),
                $"a control just taken from the host's fireman is sent within the time he leaves one, though the sum rounds past it ({raw:R} s), and his section is taken");
        }

        /// <summary>The road is followed for a player looking at the fire whatever it wants, so it is known once the fire is right.</summary>
        internal static void RoadFollowed(SimGameParams gameParams, Action<bool, string> check)
        {
            var rig = Rig(gameParams, oil: false);
            var byCar = (System.Collections.IDictionary)AccessTools.Field(typeof(FiremanRig), "ByCar").GetValue(null);
            var lookedAt = AccessTools.Field(typeof(FiremanRig), "lookedAt");
            var here = Net.SimulatedHereCheck;
            byCar[rig.Car] = rig;
            try
            {
                Net.SimulatedHereCheck = null;
                AccessTools.Field(typeof(FiremanRig), "clock").SetValue(rig, 100f);
                var said = FireOverlay.ThenRoad(new Advice(AdviceLevel.Watch, "Fire the bright spots"), rig.Car);
                check(said.Text == "Fire the bright spots" && (float)lookedAt.GetValue(rig) == 100f,
                    "the road ahead is followed on while the fire wants something, which is said first");
            }
            finally
            {
                Net.SimulatedHereCheck = here;
                byCar.Remove(rig.Car);
            }
        }

        private static FiremanRig Rig(SimGameParams gameParams, bool oil)
        {
            var car = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(car, new IntPtr(1));
            var logicType = AccessTools.Field(typeof(TrainCar), "logicCar").FieldType;
            var logic = FormatterServices.GetUninitializedObject(logicType);
            AccessTools.Field(logicType, "ID").SetValue(logic, "L-097");
            AccessTools.Field(typeof(TrainCar), "logicCar").SetValue(car, logic);
            var rig = (FiremanRig)FormatterServices.GetUninitializedObject(typeof(FiremanRig));
            void Set(string field, object value) => AccessTools.Field(typeof(FiremanRig), field).SetValue(rig, value);
            var boiler = Program.Lms8FInjectorSetup(gameParams).Boiler;
            boiler.pressureReadOut.Value = 10.2f;
            boiler.waterLevelReadOut.Value = 0.8f;
            Set("<Car>k__BackingField", car);
            Set("boiler", boiler);
            var def = new FireboxDefinition { ID = "firebox", maxCoalCapacity = 450f, burnTime = 100f, efficiencyAtMaxCombustion = 0.6f };
            if (oil)
            {
                Set("<OilFireman>k__BackingField", new AutoOilFireman());
                Set("<OilFirebox>k__BackingField", new RealisticOilFirebox(def, null));
            }
            else
            {
                var firebox = new RealisticFirebox(def, null);
                firebox.SetGameParams(gameParams);
                Set("<CoalFireman>k__BackingField", new AutoFireman());
                Set("<Firebox>k__BackingField", firebox);
            }
            return rig;
        }
    }
}
