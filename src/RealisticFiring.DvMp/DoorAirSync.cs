using System.Collections.Generic;
using System.Linq;
using DvMp.Api;
using RealisticFiring.Core;
using RealisticFiring.Visuals;

namespace RealisticFiring.DvMp
{
 internal static class DoorAirSync
    {
        // Door air is taken only from near the engine, as a hand could reach it, in m.
        private const float Reach = 30f;

        private static ushort sent;
        private static readonly Dictionary<uint, (byte Source, ushort Seq)> Heard = new Dictionary<uint, (byte, ushort)>();

        internal static void Register() =>
            DvMpApi.RegisterHandler(Wire.DoorAir, Integration.Handler("another player's fire door air", OnDoorAir));

        internal static void Clear() => Heard.Clear();

        internal static void Forget(byte player)
        {
            foreach (var car in Heard.Where(h => h.Value.Source == player).Select(h => h.Key).ToList())
                Heard.Remove(car);
        }

        /// <summary>Whether <paramref name="source"/>'s word <paramref name="seq"/> on <paramref name="car"/> is newer than the last heard from it.</summary>
        internal static bool Fresh(uint car, byte source, ushort seq, Dictionary<uint, (byte Source, ushort Seq)> heard)
        {
            if (heard.TryGetValue(car, out var last) && last.Source == source && !Shed.ShedNet.Newer(seq, last.Seq))
                return false;
            heard[car] = (source, seq);
            return true;
        }

        internal static bool Known(byte air) => air == (byte)AutoFireDoorAir.Admitted || air == (byte)AutoFireDoorAir.Exhausted;

        /// <summary>This game's own door, for everyone else (<see cref="Net.DoorAirSender"/>).</summary>
        internal static void Send(TrainCar car, AutoFireDoorAir air)
        {
            if (car == null || !DvMpApi.InSession || DvMpApi.Players.Count < 2 || !DvMpApi.TryGetNetId(car, out var id))
                return;
            DvMpApi.SendToOthers(Wire.DoorAir, Wire.DoorAirMessage(id, (byte)air, ++sent));
        }

        private static void OnDoorAir(byte sender, byte[] message)
        {
            if (!Wire.ReadDoorAir(message, out var id, out var air, out var seq) || !Known(air)
                || !DvMpApi.TryGetCar(id, out var car) || car == null
                || !DvMpApi.TryGetPlace(sender, out var position, out var on) || !NetActions.Near(position, on, car))
                return;
            if (Fresh(id, sender, seq, Heard))
                AutoFireDoorSounds.Remote(car, (AutoFireDoorAir)air);
        }
    }
}
