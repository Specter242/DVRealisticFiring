using DvMp.Api;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.DvMp
{
 internal static class FireActions
    {
        private static ushort sent;
        private static readonly GuestActions Players = new GuestActions();

        internal static void Register()
        {
            DvMpApi.RegisterHandler(Wire.Action, Integration.Handler("another player's action on a fire", OnAction));
            DvMpApi.OwnerChanged += (car, owner) => Integration.Guard("a loco's new owner", () =>
            {
                if (owner != DvMpApi.LocalPlayerId)
                    FireController.PumpAgain(car);
            });
            DvMpApi.SimulationChanged += (car, here) => Integration.Guard("a loco leaving this game", () =>
            {
                if (!here)
                    NetActions.LetGoOf(car);
            });
        }

        internal static void Clear() => Players.Clear();

        internal static void Forget(byte player) => Players.Forget(player);

 internal static void Send(TrainCar car, FireAction action, int zone, int direction, float value)
        {
            if (!DvMpApi.TryGetNetId(car, out var id))
            {
                Integration.Warn($"{car?.ID}: could not send {action} to the loco's driver (no DvMp ID for the car)");
                return;
            }
            var message = new Wire.ActionMessage
            {
                Car = id,
                Action = action,
                Zone = (sbyte)Mathf.Clamp(zone, -1, GrateLayout.ZoneCount - 1),
                Direction = (sbyte)Mathf.Clamp(direction, -1, 3),
                Value = value,
                Seq = ++sent,
                Origin = DvMpApi.LocalPlayerId,
            };
            DvMpApi.SendToOwner(car, Wire.Action, Wire.Write(message));
        }

        // Real time, in ms, for the pacing: DvMp has no session tick.
        private const uint TicksPerSecond = 1000;

        private static void OnAction(byte sender, byte[] payload)
        {
            if (!Wire.ReadAction(payload, out var m) || !DvMpApi.TryGetCar(m.Car, out var car) || car == null)
                return;
            // The first sender's own, or one passed on once by a game that had just lost the loco.
            if (!m.Relayed && m.Origin != sender)
                return;
            if (Net.Follows(car))
            {
                if (!m.Relayed && DvMpApi.TryGetOwner(car, out var owner) && owner != DvMpApi.LocalPlayerId)
                {
                    m.Relayed = true;
                    DvMpApi.SendToOwner(car, Wire.Action, Wire.Write(m));
                }
                return;
            }
            var player = m.Origin;
            // Another player is not trusted (audit 2026-11-09), as under the Multiplayer mod.
            if (!Players.Accept(player, m.Car, m.Action, m.Value, m.Seq, (uint)(Time.realtimeSinceStartup * TicksPerSecond), TicksPerSecond))
                return;
            // Letting go of the hand pump is always allowed, from anywhere.
            if (m.Action != FireAction.HandPumpOff && !Near(player, car))
            {
                Integration.Warn($"Player {player} tried to work {car.ID}'s fire from too far away");
                return;
            }
            NetActions.Apply(car, player, m.Action, m.Zone, m.Direction, m.Value, text => FireStream.Tell(player, text));
        }

        private static bool Near(byte player, TrainCar car) =>
            DvMpApi.TryGetPlace(player, out var position, out var on) && NetActions.Near(position, on, car);
    }
}
