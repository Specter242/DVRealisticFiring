using System;
using System.IO;
using DvMp.Api;
using RealisticFiring.Shed;
using UnityEngine;

namespace RealisticFiring.DvMp
{
    /// <summary>
    /// The shed stands' plugs and valves the same in every game (<see cref="ShedNet"/>):
    /// the host's word stands, as under the Multiplayer mod. A guest's change
    /// goes to the host (<see cref="DvMpApi.SendToHost"/>), which takes it or
    /// answers with its own, and passes it on to the others. A player who
    /// joins gets every stand that has changed.
    /// </summary>
    internal static class StandSync
    {
        // A stand's key, at most, in characters (the Multiplayer add-on's StandPlugPacket.MaxStand).
        private const int MaxStand = 128;

        internal static void Register()
        {
            ShedNet.SessionCheck = () => DvMpApi.InSession;
            ShedNet.LocalPlayerId = () => DvMpApi.InSession ? DvMpApi.LocalPlayerId : (byte?)null;
            ShedNet.CarId = car => DvMpApi.TryGetNetId(car, out var id) ? id : 0u;
            ShedNet.CarOf = id => DvMpApi.TryGetCar(id, out var car) ? car : null;
            ShedNet.PlugSender = SendPlug;
            ShedNet.ValveSender = SendValve;
            DvMpApi.RegisterHostHandler(Wire.StandPlug, Integration.Handler("a guest's stand plug", OnHostPlug));
            DvMpApi.RegisterHostHandler(Wire.StandValve, Integration.Handler("a guest's stand valve", OnHostValve));
            DvMpApi.RegisterHandler(Wire.StandPlug, Integration.Handler("the host's stand plug", OnPlug));
            DvMpApi.RegisterHandler(Wire.StandValve, Integration.Handler("the host's stand valve", OnValve));
            DvMpApi.PlayerJoined += player => Integration.Guard("a player's joining", () => SendStands(player.Id));
        }

        internal static void Started()
        {
        }

        // ---- Bytes ----

        internal static byte[] PlugMessage(string key, PlugReport report, bool poseOnly) => Wire.Write(w =>
        {
            w.Write(Wire.Clean(key, MaxStand));
            w.Write((byte)report.Place);
            w.Write(report.Holder);
            w.Write(report.Car);
            w.Write(report.Position.x);
            w.Write(report.Position.y);
            w.Write(report.Position.z);
            w.Write(report.Rotation.x);
            w.Write(report.Rotation.y);
            w.Write(report.Rotation.z);
            w.Write(report.Rotation.w);
            w.Write(report.Settled);
            w.Write(poseOnly);
            w.Write(report.Seq);
        });

        /// <summary>A plug message's stand and report; false where it makes no sense (an unknown place, a pose not a number or far off the map).</summary>
        internal static bool ReadPlug(byte[] message, out string key, out PlugReport report, out bool poseOnly)
        {
            string k = null;
            var got = default(PlugReport);
            var pose = false;
            var ok = Wire.Read(message, r =>
            {
                k = r.ReadString();
                var place = r.ReadByte();
                got.Holder = r.ReadByte();
                got.Car = r.ReadUInt32();
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                got.Settled = r.ReadBoolean();
                pose = r.ReadBoolean();
                got.Seq = r.ReadUInt16();
                if (string.IsNullOrEmpty(k) || k.Length > MaxStand || !Enum.IsDefined(typeof(PlugPlace), place)
                    || !Wire.Finite(p) || p.sqrMagnitude > 1e12f
                    || !Wire.Finite(q.x) || !Wire.Finite(q.y) || !Wire.Finite(q.z) || !Wire.Finite(q.w))
                    return false;
                var length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
                if (length < 0.5f || length > 1.5f)
                    return false;
                got.Place = (PlugPlace)place;
                got.Position = p;
                got.Rotation = new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
                return true;
            });
            key = k;
            report = got;
            poseOnly = pose;
            return ok;
        }

        internal static byte[] ValveMessage(string key, float value, ushort seq) => Wire.Write(w =>
        {
            w.Write(Wire.Clean(key, MaxStand));
            w.Write(value);
            w.Write(seq);
        });

        internal static bool ReadValve(byte[] message, out string key, out float value, out ushort seq)
        {
            string k = null;
            float v = 0f;
            ushort s = 0;
            var ok = Wire.Read(message, r =>
            {
                k = r.ReadString();
                v = r.ReadSingle();
                s = r.ReadUInt16();
                return !string.IsNullOrEmpty(k) && k.Length <= MaxStand && Wire.Finite(v);
            });
            key = k;
            value = Mathf.Clamp01(v);
            seq = s;
            return ok;
        }

        // ---- Sending ----

        private static void SendPlug(string key, PlugReport report, bool poseOnly)
        {
            if (!DvMpApi.InSession)
                return;
            var message = PlugMessage(key, report, poseOnly);
            if (DvMpApi.IsHost)
            {
                if (DvMpApi.Players.Count > 1)
                    DvMpApi.SendToOthers(Wire.StandPlug, message, reliable: !poseOnly);
            }
            else
            {
                DvMpApi.SendToHost(Wire.StandPlug, message, reliable: !poseOnly);
            }
        }

        private static void SendValve(string key, float value, ushort seq)
        {
            if (!DvMpApi.InSession)
                return;
            var message = ValveMessage(key, value, seq);
            if (DvMpApi.IsHost)
            {
                if (DvMpApi.Players.Count > 1)
                    DvMpApi.SendToOthers(Wire.StandValve, message);
            }
            else
            {
                DvMpApi.SendToHost(Wire.StandValve, message);
            }
        }

        // On the host: to the player who joined, every stand that has changed.
        private static void SendStands(byte player)
        {
            if (!DvMpApi.IsHost)
                return;
            foreach (var (key, plug, valve) in ShedNet.Changed())
            {
                if (plug.HasValue)
                    DvMpApi.SendToPlayer(player, Wire.StandPlug, PlugMessage(key, plug.Value, false));
                if (valve.HasValue)
                    DvMpApi.SendToPlayer(player, Wire.StandValve, ValveMessage(key, valve.Value.Value, valve.Value.Seq));
            }
        }

        // To every player but the host and one.
        private static void SendToOthersBut(byte but, string channel, byte[] message, bool reliable)
        {
            foreach (var player in DvMpApi.Players)
            {
                if (!player.IsLocal && player.Id != but)
                    DvMpApi.SendToPlayer(player.Id, channel, message, reliable);
            }
        }

        // ---- Receiving ----

        private static void OnHostPlug(byte sender, byte[] message)
        {
            if (sender == DvMpApi.HostPlayerId || !ReadPlug(message, out var key, out var report, out var poseOnly))
                return;
            var at = DvMpApi.TryGetPlace(sender, out var position, out _) ? position : new Vector3(float.MaxValue, 0f, 0f);
            var relay = ShedNet.HostPlug(key, report, poseOnly, sender, at, out var reply);
            // The others, the sender having it already; or everyone, where it was refused or changed here.
            if (relay == Relay.Others)
                SendToOthersBut(sender, Wire.StandPlug, PlugMessage(key, reply, poseOnly), !poseOnly);
            else if (relay == Relay.Everyone)
                DvMpApi.SendToOthers(Wire.StandPlug, PlugMessage(key, reply, false));
        }

        private static void OnHostValve(byte sender, byte[] message)
        {
            if (sender == DvMpApi.HostPlayerId || !ReadValve(message, out var key, out var value, out var seq))
                return;
            var at = DvMpApi.TryGetPlace(sender, out var position, out _) ? position : new Vector3(float.MaxValue, 0f, 0f);
            var relay = ShedNet.HostValve(key, value, seq, sender, at, out var replyValue, out var replySeq);
            var reply = ValveMessage(key, replyValue, replySeq);
            if (relay == Relay.Others)
                SendToOthersBut(sender, Wire.StandValve, reply, true);
            else if (relay == Relay.Everyone)
                DvMpApi.SendToOthers(Wire.StandValve, reply);
        }

        private static void OnPlug(byte sender, byte[] message)
        {
            if (DvMpApi.IsHost || sender != DvMpApi.HostPlayerId || !ReadPlug(message, out var key, out var report, out var poseOnly))
                return;
            ShedNet.ClientPlug(key, report, poseOnly);
        }

        private static void OnValve(byte sender, byte[] message)
        {
            if (DvMpApi.IsHost || sender != DvMpApi.HostPlayerId || !ReadValve(message, out var key, out var value, out var seq))
                return;
            ShedNet.ClientValve(key, value, seq);
        }
    }
}
