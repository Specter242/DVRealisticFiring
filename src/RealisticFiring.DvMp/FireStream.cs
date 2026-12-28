using System.Collections.Generic;
using DvMp.Api;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.DvMp
{
 internal static class FireStream
    {
        // Each loco's state goes this often, a second, to each player within this of it, in m.
        private const int PerSecond = 4;
        private const float Reach = 250f;

        private static float due;
        private static readonly List<byte> near = new List<byte>();

        internal static void Register()
        {
            DvMpApi.RegisterHandler(Wire.Mirror, Integration.Handler("a loco's state from its owner", OnMirror));
            DvMpApi.RegisterHandler(Wire.Event, Integration.Handler("a fire event from a loco's owner", OnEvent));
            DvMpApi.RegisterHandler(Wire.Notice, Integration.Handler("a notice from a loco's owner", OnNotice));
        }

        internal static void Clear() => due = 0f;

        internal static void Tick(float now)
        {
            if (now < due)
                return;
            due = now + 1f / PerSecond;
            var players = DvMpApi.Players;
            if (players.Count < 2)
                return;
            foreach (var car in Integration.Cars)
            {
                if (car == null || Net.Follows(car) || !DvMpApi.TryGetNetId(car, out var id))
                    continue;
                near.Clear();
                var at = car.transform.position;
                foreach (var player in players)
                {
                    if (!player.IsLocal && DvMpApi.TryGetPlace(player.Id, out var place, out var inCar)
                        && (inCar == car || (place - at).sqrMagnitude <= Reach * Reach))
                        near.Add(player.Id);
                }
                if (near.Count == 0)
                    continue;
                var data = ClientMirror.Capture(car, out var reliable);
                if (data == null)
                    continue;
                var message = Wire.MirrorMessage(id, data);
                foreach (var player in near)
                    DvMpApi.SendToPlayer(player, Wire.Mirror, message, reliable);
            }
        }

        private static void OnMirror(byte sender, byte[] message)
        {
            if (!Wire.ReadMirror(message, out var id, out var data) || !DvMpApi.TryGetCar(id, out var car) || car == null
                || !Net.Follows(car) || !DvMpApi.TryGetOwner(car, out var owner) || owner != sender)
                return;
            ClientMirror.Apply(car, data, fittings: false);
        }

        /// <summary>On the game simulating <paramref name="car"/>: what its fire did, for everyone else (<see cref="Net.Broadcaster"/>).</summary>
        internal static void Broadcast(TrainCar car, FireEvent fireEvent, float value)
        {
            if (DvMpApi.Players.Count < 2 || !DvMpApi.TryGetNetId(car, out var id))
                return;
            DvMpApi.SendToOthers(Wire.Event, Wire.EventMessage(id, fireEvent, value));
        }

        private static void OnEvent(byte sender, byte[] message)
        {
            if (!Wire.ReadEvent(message, out var id, out var fireEvent, out var value) || !DvMpApi.TryGetCar(id, out var car) || car == null
                || !Net.Follows(car))
                return;
            Net.Receive(car, fireEvent, value);
        }

        /// <summary>Tells <paramref name="player"/> <paramref name="text"/> under their crosshair.</summary>
        internal static void Tell(byte player, string text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            if (player == DvMpApi.LocalPlayerId)
                FireController.Announce(text);
            else
                DvMpApi.SendToPlayer(player, Wire.Notice, Wire.NoticeMessage(text));
        }

        private static void OnNotice(byte sender, byte[] message)
        {
            var text = Wire.ReadNotice(message);
            if (!string.IsNullOrEmpty(text))
                FireController.Announce(text);
        }
    }
}
