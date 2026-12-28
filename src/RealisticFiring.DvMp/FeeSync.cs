using System.Collections.Generic;
using DvMp.Api;
using RealisticFiring.Sim;

namespace RealisticFiring.DvMp
{
 internal static class FeeSync
    {
        private const float SendEvery = 1f;
        private static float due;

        private sealed class Owed
        {
            public double Units;
            public float SteamKg, HotKg;
        }

        private static readonly Dictionary<TrainCar, Owed> owed = new Dictionary<TrainCar, Owed>();

        /// <summary>The host's count of fee messages taken, and their units and kilograms (for the two-player test).</summary>
        internal static int Received;
        internal static double ReceivedUnits;
        internal static float ReceivedKg;

        internal static void Register()
        {
            DvMpApi.RegisterHostHandler(Wire.Fee, Integration.Handler("a guest owner's fees", OnHostFee));
            // Before the engine goes: what it owes still goes from this game, which billed it.
            DvMpApi.SimulationEnding += car => Integration.Guard("an engine's fees before a handoff", () => Send(car));
        }

        internal static void Clear()
        {
            owed.Clear();
            due = 0f;
            Received = 0;
            ReceivedUnits = 0.0;
            ReceivedKg = 0f;
        }

 internal static bool AddUnits(TrainCar car, double units)
        {
            if (!DvMpApi.IsGuest || !(units > 0.0) || double.IsInfinity(units) || !DvMpApi.TryGetNetId(car, out _))
                return false;
            Of(car).Units += units;
            return true;
        }

 internal static bool AddPlant(TrainCar car, float steamKg, float hotKg)
        {
            if (!DvMpApi.IsGuest || !Wire.Finite(steamKg) || !Wire.Finite(hotKg) || steamKg < 0f || hotKg < 0f
                || !(steamKg + hotKg > 0f) || !DvMpApi.TryGetNetId(car, out _))
                return false;
            var o = Of(car);
            o.SteamKg += steamKg;
            o.HotKg += hotKg;
            return true;
        }

        private static Owed Of(TrainCar car)
        {
            if (!owed.TryGetValue(car, out var o))
                owed[car] = o = new Owed();
            return o;
        }

        internal static void Tick(float now)
        {
            if (now < due || owed.Count == 0)
                return;
            due = now + SendEvery;
            foreach (var car in new List<TrainCar>(owed.Keys))
                Send(car);
        }

        private static void Send(TrainCar car)
        {
            if (car == null || !owed.TryGetValue(car, out var o))
                return;
            owed.Remove(car);
            if (!DvMpApi.IsGuest || !DvMpApi.TryGetNetId(car, out var id))
                return;
            // Each message within its bounds; a larger sum (none in a second's play) goes in several.
            while (o.Units > 0.0 || o.SteamKg > 0f || o.HotKg > 0f)
            {
                var m = new Wire.FeeMessage
                {
                    Car = id,
                    Units = System.Math.Min(o.Units, Wire.MostFeeUnits),
                    SteamKg = System.Math.Min(o.SteamKg, Wire.MostPlantKg),
                    HotKg = System.Math.Min(o.HotKg, Wire.MostPlantKg),
                };
                DvMpApi.SendToHost(Wire.Fee, Wire.Write(m));
                o.Units -= m.Units;
                o.SteamKg -= m.SteamKg;
                o.HotKg -= m.HotKg;
            }
        }

        private static void OnHostFee(byte player, byte[] payload)
        {
            if (!Wire.ReadFee(payload, out var m) || !DvMpApi.TryGetCar(m.Car, out var car) || car == null)
                return;
            Received++;
            if (m.Units > 0.0)
            {
                var fees = FeesOf(car);
                if (fees != null && fees.AddFromOwner(m.Units))
                    ReceivedUnits += m.Units;
                else
                    Integration.Warn($"{car.ID}: a fee at the career manager from player {player} not added here ({m.Units:F2} units): this game bills the engine elsewhere");
            }
            if (m.SteamKg > 0f || m.HotKg > 0f)
            {
                PlantFee.Bill(car, m.SteamKg, m.HotKg);
                ReceivedKg += m.SteamKg + m.HotKg;
            }
        }

        private static OwnedEngineFees FeesOf(TrainCar car)
        {
            if (FireboxRegistry.TryGet(car, out var coal))
                return coal.Fees;
            return RealisticOilFirebox.TryGet(car, out var oil) ? oil.Fees : null;
        }
    }
}
