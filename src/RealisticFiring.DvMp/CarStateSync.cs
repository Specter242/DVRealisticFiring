using System;
using System.Collections.Generic;
using DV.Simulation.Cars;
using DvMp.Api;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RealisticFiring.Sim;

namespace RealisticFiring.DvMp
{
 internal static class CarStateSync
    {
        private const float Every = 2f;
        private static float due;

        // What was set last for each car, so an unchanged save is not sent again.
        private static readonly Dictionary<TrainCar, string> Set = new Dictionary<TrainCar, string>();

        internal static void Register()
        {
            DvMpApi.SimulationEnding += car => Integration.Guard("a loco's last state before a handoff", () => Publish(car, ending: true));
            DvMpApi.SimulationChanged += (car, here) => Integration.Guard("a loco coming to this game", () =>
            {
                if (here)
                    Resume(car);
                else
                    Set.Remove(car);
            });
        }

        internal static void Started()
        {
            Set.Clear();
            due = 0f;
        }

        internal static void Ended() => Set.Clear();

        internal static void Tick(float now)
        {
            if (now < due || !DvMpApi.IsGuest)
                return;
            due = now + Every;
            foreach (var car in Integration.Cars)
            {
                if (car != null && !Net.Follows(car))
                    Publish(car, ending: false);
            }
        }

        private static void Publish(TrainCar car, bool ending)
        {
            if (car == null || !DvMpApi.IsSimulatedHere(car))
                return;
            var saver = car.GetComponent<SimCarStateSave>();
            var save = saver != null ? saver.GetStateSaveData() : null;
            if (save == null)
                return;
            var text = save.ToString(Formatting.None);
            if (!ending && Set.TryGetValue(car, out var last) && last == text)
                return;
            var state = Wire.Write(new Wire.CarStateMessage { Ending = ending, Layout = ClientMirror.LayoutSignature, Save = text });
            if (state.Length > DvMpApi.MaxPayload)
            {
                Integration.Warn($"{car.ID}: its save is {state.Length} bytes packed, more than DvMp carries; its next driver starts from DvMp's handoff alone");
                return;
            }
            if (DvMpApi.SetCarState(car, Wire.CarState, state))
                Set[car] = text;
        }

        private static void Resume(TrainCar car)
        {
            if (!DvMpApi.TryGetCarState(car, Wire.CarState, out var state) || !Wire.ReadCarState(state, out var m))
                return;
            if (m.Ending)
                return;
            if (m.Layout != ClientMirror.LayoutSignature)
            {
                Integration.Warn($"{car.ID}: its last owner's save is another build's; not taken");
                return;
            }
            var saver = car.GetComponent<SimCarStateSave>();
            if (saver == null)
                return;
            JObject save;
            try
            {
                save = JObject.Parse(m.Save);
            }
            catch (JsonException e)
            {
                Integration.Warn($"{car.ID}: its last owner's save does not read ({e.Message}); not taken");
                return;
            }
            saver.SetStateSaveData(save);
            Integration.Log($"{car.ID}: its last driver left without handing it over; its fire goes on from their last save");
        }
    }
}
