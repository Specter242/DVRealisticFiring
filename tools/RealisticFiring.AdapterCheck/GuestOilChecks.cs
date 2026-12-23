using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
 internal static class GuestOilChecks
    {
        internal static void Run(SimGameParams gameParams, Action<bool, string> check)
        {
            var savedClient = Net.ClientCheck;
            var savedSettings = Main.Settings;
            var savedLine = RealisticOilFirebox.HouseLineOf;
            var savedReach = RealisticOilFirebox.StandReachesOf;
            var savedExhaust = RealisticOilFirebox.ExhaustOf;
            try
            {
                Main.Settings = new Settings();
                var pressure = new Port("boiler", new PortDefinition(PortType.READONLY_OUT, PortValueType.PRESSURE, "PRESSURE"), 1f);
                RealisticOilFirebox Build()
                {
                    var oil = new RealisticOilFirebox(new FireboxDefinition { ID = "firebox", maxCoalCapacity = 60f, burnTime = 180f }, null);
                    oil.SetGameParams(gameParams);
                    foreach (var reference in oil.GetAllPortReferences())
                        reference.SetPortReference(reference.id.EndsWith("BOILER_PRESSURE") ? pressure
                            : new Port("src", new PortDefinition(PortType.READONLY_OUT, PortValueType.GENERIC, "OUT"), 0f));
                    return oil;
                }
                void Tick(RealisticOilFirebox oil)
                {
                    for (var i = 0; i < 110; i++)
                        oil.Tick(0.02f);
                }
                // The line is found by the engine's exhaust, which must be looked for on a guest as well.
                var exhaust = (SteamExhaust)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(SteamExhaust));
                var opening = 0f;
                var reaches = false;
                RealisticOilFirebox.ExhaustOf = _ => exhaust;
                RealisticOilFirebox.HouseLineOf = (_, sim) => sim == exhaust ? opening : 0f;
                RealisticOilFirebox.StandReachesOf = _ => reaches;

                var host = Build();
                var guest = Build();
                CheckValveStop(host, guest, check);
                check(Math.Abs(guest.Model.MaxFeed - 1.15f * 60f / 180f) < 1e-5f,
                    "the S060 oil burner scales maximum feed to its own stock firebox on both peers");
                Net.ClientCheck = () => true;
                var steps = AccessTools.Method(typeof(Api), "ReadOil");
                Dictionary<string, object> Burner()
                {
                    var readings = new Dictionary<string, object>();
                    steps.Invoke(null, new object[] { readings, guest, null });
                    return (Dictionary<string, object>)readings["burner"];
                }
                string Advice() => FiringAdvice.ForOil(FireController.ReadOil(guest)).Text;
                bool Done(int step) => FiringAdvice.Steps(FireController.ReadOil(guest))[step].Done;

                Tick(guest);
                check(!guest.StandReaches && !guest.Model.OnSteamLine && Advice().Contains("tow her"),
                    "a guest's dead oil burner away from a stand is told to be towed to one");
                reaches = true;
                Tick(guest);
                check(guest.StandReaches && Advice().Contains("plug the stand's blower line"),
                    $"a guest's dead oil burner by a stand is told to plug its line in ('{Advice()}')");
                opening = 0.5f;
                Tick(guest);
                var burner = Burner();
                check(guest.Model.OnSteamLine && Math.Abs(guest.SteamLineOpening - 0.5f) < 1e-4f && Done(0)
                      && (bool)burner["onShedSteam"] && Math.Abs((float)burner["steamLinePct"] - 50f) < 1e-2f,
                    $"a guest's lighting steps tick shop steam with the stand's line in and its valve open (line {guest.SteamLineOpening:P0})");
                check(Visuals.GaugeNeedle.AtomizerGaugeBar(guest) > 0f,
                    $"a guest's atomizer gauge shows the stand's steam ({Visuals.GaugeNeedle.AtomizerGaugeBar(guest):F1} bar)");

                // The oil's temperature is the host's, and no tick of the guest's own takes it or the steam away.
                host.Model.Restore(false, OilFire.ColdBrick, 61f, 0f);
                Net.ClientCheck = () => false;
                var packet = ClientMirror.Capture(null, null, null, null, host);
                Net.ClientCheck = () => true;
                ClientMirror.Apply(packet, null, null, null, null, guest, "oil guest");
                Tick(guest);
                check(Math.Abs(guest.Model.OilTemperature - 61f) < 1e-3f && guest.Model.OnSteamLine && Done(1)
                      && Math.Abs((float)Burner()["oilC"] - 61f) < 1e-3f
                      && FiringAdvice.Steps(FireController.ReadOil(guest))[1].How.Contains("now 61 °C"),
                    $"a guest reads the host's oil temperature ({guest.Model.OilTemperature:F0} °C) and its step ticks");

                // The host's boiler making more than the line has: its own steam again.
                pressure.Value = 10f;
                Tick(guest);
                check(!guest.Model.OnSteamLine && Done(0), "a guest's burner takes the boiler's steam once the host's boiler is the stronger");
                pressure.Value = 1f;
                opening = 0f;
                Tick(guest);
                check(!guest.Model.OnSteamLine && !Done(0), "a guest's shop steam goes with the stand's valve shut");

                // A running engine's fire out on the host: no cold start on the guest (tracker #147).
                host.Model.Restore(false, 1000f, 61f, 0f);
                Net.ClientCheck = () => false;
                packet = ClientMirror.Capture(null, null, null, null, host);
                Net.ClientCheck = () => true;
                ClientMirror.Apply(packet, null, null, null, null, guest, "oil guest");
                Tick(guest);
                var outReading = FireController.ReadOil(guest);
                check(!FiringAdvice.IsCold(outReading) && FiringAdvice.ForOil(outReading).LightingStep == 0 && ((List<object>)Burner()["lighting"]).Count == 0
                      && FireController.FireUpStep(new OilReading { BrickTemperature = 1000f, BoilerPressure = 15f, OilTemperature = 60f, GlassLevel = 1f }, new Advice(AdviceLevel.Ok, "")) == null,
                    $"a guest's oil engine with hot brick and its fire out gets no cold-start steps ('{Advice()}')");

                // Not a guest's fire: no port is worked, nor the fire stepped.
                check(!guest.Model.FireOn && Math.Abs(guest.Model.OilTemperature - 61f) < 1e-3f, "a guest's oil burner is still not simulated");

                CheckBoiler(gameParams, check);
            }
            finally
            {
                Net.ClientCheck = savedClient;
                Main.Settings = savedSettings;
                RealisticOilFirebox.HouseLineOf = savedLine;
                RealisticOilFirebox.StandReachesOf = savedReach;
                RealisticOilFirebox.ExhaustOf = savedExhaust;
            }
        }

        private static void CheckValveStop(RealisticOilFirebox host, RealisticOilFirebox guest, Action<bool, string> check)
        {
            var actions = new GuestActions();
            bool Accept(ushort seq, float at, uint engine = 5) => actions.Accept(1, engine, FireAction.SetValveStop, at, seq, 100, 24);
            check(!Accept(1, float.NaN) && !Accept(1, 1.2f) && !Accept(1, -0.2f)
                  && Accept(65535, 0.4f) && Accept(0, 0f) && !Accept(65535, 0.4f) && !Accept(0, 0.4f),
                "invalid, repeated or late stop settings cannot reverse a guest's release, even across sequence wrap");
            check(Accept(20, 0.4f, engine: 6) && Accept(19, 0.4f), "a later stop on one engine does not drop another engine's");
            actions.Forget(1);
            check(Accept(65535, 0.4f), "a rejoining guest can work the stop again");

            void Mirror() => ClientMirror.Apply(ClientMirror.Capture(null, null, null, null, host),
                null, null, null, null, guest, "oil guest");
            guest.Stop.Restore(0.9f);
            host.SetValveStop(0.4f);
            host.SetValveStop(0.4f);
            Mirror();
            var shared = guest.Stop.At == 0.4f;
            // A setting nothing else in the packet has, so its bytes are the stop's.
            const float marked = 0.7123f;
            host.SetValveStop(0f);
            host.SetValveStop(marked);
            var broken = ClientMirror.Capture(null, null, null, null, host);
            var bytes = BitConverter.GetBytes(marked);
            var places = Enumerable.Range(0, broken.Length - sizeof(float) + 1).Where(i => broken.Skip(i).Take(sizeof(float)).SequenceEqual(bytes)).ToList();
            if (places.Count == 1)
                BitConverter.GetBytes(float.NaN).CopyTo(broken, places[0]);
            ClientMirror.Apply(broken, null, null, null, null, guest, "oil guest");
            var intact = places.Count == 1 && guest.Stop.At == 0.4f;
            host.SetValveStop(0f);
            host.SetValveStop(0f);
            Mirror();
            check(shared && intact && !guest.Stop.In && !host.Stop.In,
                "the simulator replaces a stale firing valve stop and shares its removal, ignoring a damaged snapshot");
        }

        // The tubes' soot and scale and the fusible plug, which the Firing pages and the readings API show.
        private static void CheckBoiler(SimGameParams gameParams, Action<bool, string> check)
        {
            Net.ClientCheck = () => false;
            var hostWater = BoilerWaterRig.Create(Program.Lms8FInjectorSetup(gameParams).Boiler, null, BoilerWaterRig.Guard.FusiblePlug);
            var guestWater = BoilerWaterRig.Create(Program.Lms8FInjectorSetup(gameParams).Boiler, null, BoilerWaterRig.Guard.FusiblePlug);
            hostWater.Fouling.Restore(120f, 0.04f);
            hostWater.Plug.Restore(false, 233f);
            var packet = ClientMirror.Capture(null, null, hostWater, null, null);
            Net.ClientCheck = () => true;
            ClientMirror.Apply(packet, null, null, guestWater, null, null, "fouled guest");
            check(Math.Abs(guestWater.Fouling.ScaleMass - 120f) < 1e-3f && Math.Abs(guestWater.Fouling.SootLoss - 0.04f) < 1e-5f
                  && Math.Abs(guestWater.Plug.CoreTemperature - 233f) < 1e-3f && !guestWater.Plug.Melted,
                $"a guest reads the host's soot ({guestWater.Fouling.SootLoss:P0}), scale ({guestWater.Fouling.ScaleMass:F0} kg), and fusible plug ({guestWater.Plug.CoreTemperature:F0} °C)");
            Net.ClientCheck = () => false;
        }
    }
}
