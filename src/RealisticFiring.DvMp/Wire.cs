using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using RealisticFiring.Core;

namespace RealisticFiring.DvMp
{
    /// <summary>
    /// The add-on's channels and state keys, and their messages' bytes. Cars
    /// go by DvMp's car ID (uint). Every reader is bounded and returns false
    /// on a short, long, or unfinite message, so a damaged one is dropped
    /// whole. No DvMp types here, so the adapter checks run it offline.
    /// </summary>
    internal static class Wire
    {
        internal const string Prefix = "RealisticFiring.";

        // Messages.
        internal const string Mirror = Prefix + "mirror";
        internal const string Event = Prefix + "event";
        internal const string Action = Prefix + "action";
        internal const string Notice = Prefix + "notice";
        internal const string DoorAir = Prefix + "doorair";
        internal const string StandPlug = Prefix + "stand.plug";
        internal const string StandValve = Prefix + "stand.valve";
        internal const string FuelAction = Prefix + "fuel.action";
        internal const string FuelState = Prefix + "fuel.state";
        internal const string Fee = Prefix + "fee";

        // States: a car's, and the world's (the host's).
        internal const string CarState = Prefix + "car";
        internal const string Rules = Prefix + "rules";
        internal const string Fittings = Prefix + "fittings";

        // Separate from Fittings, whose fixed layout older peers read to the last byte.
        internal const string Locomotives = Prefix + "locomotives";

        internal static byte[] BuiltState(IReadOnlyList<HostLocomotive> engines) =>
            Write(writer => HostLocomotives.Write(writer, engines));

        internal static bool ReadBuilt(byte[] state, out HostLocomotive[] engines)
        {
            HostLocomotive[] read = null;
            var ok = Read(state, reader => HostLocomotives.TryRead(reader, out read));
            engines = ok ? read : Array.Empty<HostLocomotive>();
            return ok;
        }

        // Join settings: one per part of the session's shape.
        internal const string ShapePrefix = Prefix + "shape.";

        /// <summary>The longest notice, in characters.</summary>
        internal const int MaxNotice = 400;

        internal static byte[] Write(Action<BinaryWriter> write)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                    write(writer);
                return stream.ToArray();
            }
        }

        /// <summary>Reads <paramref name="data"/> whole with <paramref name="read"/>; false if it throws or leaves bytes over.</summary>
        internal static bool Read(byte[] data, Func<BinaryReader, bool> read)
        {
            if (data == null)
                return false;
            try
            {
                using (var stream = new MemoryStream(data, false))
                using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
                    return read(reader) && stream.Position == stream.Length;
            }
            catch (Exception e) when (e is EndOfStreamException || e is IOException || e is InvalidDataException || e is ArgumentException || e is DecoderFallbackException)
            {
                return false;
            }
        }

        internal static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);


        internal static byte[] MirrorMessage(uint car, byte[] data) => Write(w =>
        {
            w.Write(car);
            w.Write(data);
        });

        internal static bool ReadMirror(byte[] message, out uint car, out byte[] data)
        {
            car = 0;
            data = null;
            if (message == null || message.Length < 4)
                return false;
            car = BitConverter.ToUInt32(message, 0);
            data = new byte[message.Length - 4];
            Buffer.BlockCopy(message, 4, data, 0, data.Length);
            return true;
        }

        // ---- A fire event ----

        internal static byte[] EventMessage(uint car, FireEvent fireEvent, float value) => Write(w =>
        {
            w.Write(car);
            w.Write((byte)fireEvent);
            w.Write(value);
        });

        internal static bool ReadEvent(byte[] message, out uint car, out FireEvent fireEvent, out float value)
        {
            uint c = 0;
            byte e = 0;
            float v = 0f;
            var ok = Read(message, r =>
            {
                c = r.ReadUInt32();
                e = r.ReadByte();
                v = r.ReadSingle();
                return Enum.IsDefined(typeof(FireEvent), e) && Finite(v);
            });
            car = c;
            fireEvent = (FireEvent)e;
            value = v;
            return ok;
        }


        internal struct ActionMessage
        {
            public uint Car;
            public FireAction Action;
            public sbyte Zone, Direction;
            public float Value;
            public ushort Seq;
            // Who did it: the sender, or, for one passed on by a game that had just lost the loco, its first sender.
            public byte Origin;
            public bool Relayed;
        }

        internal static byte[] Write(ActionMessage m) => Write(w =>
        {
            w.Write(m.Car);
            w.Write((byte)m.Action);
            w.Write(m.Zone);
            w.Write(m.Direction);
            w.Write(m.Value);
            w.Write(m.Seq);
            w.Write(m.Origin);
            w.Write(m.Relayed);
        });

        internal static bool ReadAction(byte[] message, out ActionMessage m)
        {
            var got = default(ActionMessage);
            var ok = Read(message, r =>
            {
                got.Car = r.ReadUInt32();
                var action = r.ReadByte();
                got.Action = (FireAction)action;
                got.Zone = r.ReadSByte();
                got.Direction = r.ReadSByte();
                got.Value = r.ReadSingle();
                got.Seq = r.ReadUInt16();
                got.Origin = r.ReadByte();
                got.Relayed = r.ReadBoolean();
                return Enum.IsDefined(typeof(FireAction), action) && Finite(got.Value);
            });
            m = got;
            return ok;
        }

        // ---- A notice for one player ----

        internal static byte[] NoticeMessage(string text) => Encoding.UTF8.GetBytes(Clean(text, MaxNotice));

        internal static string ReadNotice(byte[] message)
        {
            if (message == null || message.Length == 0 || message.Length > MaxNotice * 4)
                return null;
            try
            {
                return Clean(new UTF8Encoding(false, true).GetString(message), MaxNotice);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Cut to <paramref name="most"/> characters, control characters dropped.</summary>
        internal static string Clean(string text, int most)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            var b = new StringBuilder(Math.Min(text.Length, most));
            foreach (var c in text)
            {
                if (b.Length >= most)
                    break;
                if (!char.IsControl(c))
                    b.Append(c);
            }
            return b.ToString();
        }

        // ---- The automatic fire door's air ----

        internal static byte[] DoorAirMessage(uint car, byte air, ushort seq) => Write(w =>
        {
            w.Write(car);
            w.Write(air);
            w.Write(seq);
        });

        internal static bool ReadDoorAir(byte[] message, out uint car, out byte air, out ushort seq)
        {
            uint c = 0;
            byte a = 0;
            ushort s = 0;
            var ok = Read(message, r =>
            {
                c = r.ReadUInt32();
                a = r.ReadByte();
                s = r.ReadUInt16();
                return true;
            });
            car = c;
            air = a;
            seq = s;
            return ok;
        }

        // ---- The session's rules (the host's world state) ----

        internal static byte[] RulesState(bool hidesHud, bool lighterLightsCoal) => new[] { (byte)(hidesHud ? 1 : 0), (byte)(lighterLightsCoal ? 1 : 0) };

        internal static bool ReadRules(byte[] state, out bool hidesHud, out bool lighterLightsCoal)
        {
            hidesHud = lighterLightsCoal = false;
            if (state == null || state.Length != 2 || state[0] > 1 || state[1] > 1)
                return false;
            hidesHud = state[0] == 1;
            lighterLightsCoal = state[1] == 1;
            return true;
        }


 internal struct CarStateMessage
        {
            public bool Ending;
            public string Layout;
            public string Save;
        }

        // The format's version: a reader of another drops it.
        private const byte CarStateVersion = 1;

        internal static byte[] Write(CarStateMessage m) => Write(w =>
        {
            w.Write(CarStateVersion);
            w.Write(m.Ending);
            w.Write(m.Layout ?? "");
            var packed = Pack(m.Save ?? "");
            w.Write(packed.Length);
            w.Write(packed);
        });

        internal static bool ReadCarState(byte[] state, out CarStateMessage m)
        {
            var got = default(CarStateMessage);
            var ok = Read(state, r =>
            {
                if (r.ReadByte() != CarStateVersion)
                    return false;
                got.Ending = r.ReadBoolean();
                got.Layout = r.ReadString();
                var length = r.ReadInt32();
                if (length < 0 || length > state.Length)
                    return false;
                got.Save = Unpack(r.ReadBytes(length));
                return got.Save != null;
            });
            m = got;
            return ok;
        }

        // The largest save unpacked, in bytes.
        private const int MostSave = 4 * 1024 * 1024;

        private static byte[] Pack(string text)
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new GZipStream(stream, CompressionMode.Compress, true))
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    zip.Write(bytes, 0, bytes.Length);
                }
                return stream.ToArray();
            }
        }

        private static string Unpack(byte[] packed)
        {
            using (var input = new MemoryStream(packed, false))
            using (var zip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                var buffer = new byte[8192];
                int n;
                while ((n = zip.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    if (output.Length > MostSave)
                        return null;
                }
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        // ---- Starting fuel: a request to the game simulating an item, and the fuel and counts of those a game simulates ----

        internal static byte[] FuelActionMessage(uint item, ushort seq, byte action) => Write(w =>
        {
            w.Write(item);
            w.Write(seq);
            w.Write(action);
        });

        internal static bool ReadFuelAction(byte[] message, out uint item, out ushort seq, out byte action)
        {
            uint i = 0;
            ushort s = 0;
            byte a = 0;
            var ok = Read(message, r =>
            {
                i = r.ReadUInt32();
                s = r.ReadUInt16();
                a = r.ReadByte();
                return i != 0 && a <= Items.StartingFuelItem.LastAction;
            });
            item = i;
            seq = s;
            action = a;
            return ok;
        }

        /// <summary>An item's rag oil, kg, whether it burns, and a crate's or tin's count.</summary>
        internal struct FuelEntry
        {
            public uint Item;
            public float Oil;
            public bool Lit;
            public byte Count;
        }

        // An entry's bytes, and the most a message carries unreliably (DvMp's MaxUnreliable, 1000 bytes).
        internal const int FuelEntryBytes = 10;
        internal const int MostFuelEntries = 90;

        internal static byte[] FuelStateMessage(ushort seq, IReadOnlyList<FuelEntry> entries, int from, int count) => Write(w =>
        {
            w.Write(seq);
            w.Write((byte)count);
            for (var i = from; i < from + count; i++)
            {
                w.Write(entries[i].Item);
                w.Write(entries[i].Oil);
                w.Write(entries[i].Lit);
                w.Write(entries[i].Count);
            }
        });

        /// <summary>A fuel state message; false (nothing) if any entry is out of bounds.</summary>
        internal static bool ReadFuelState(byte[] message, out ushort seq, out List<FuelEntry> entries)
        {
            ushort s = 0;
            var got = new List<FuelEntry>();
            var ok = Read(message, r =>
            {
                s = r.ReadUInt16();
                int n = r.ReadByte();
                if (n == 0 || n > MostFuelEntries)
                    return false;
                for (var i = 0; i < n; i++)
                {
                    var e = new FuelEntry { Item = r.ReadUInt32(), Oil = r.ReadSingle(), Lit = r.ReadBoolean(), Count = r.ReadByte() };
                    if (e.Item == 0 || !Finite(e.Oil) || e.Oil < 0f || e.Oil > MostRagOil || e.Count > Items.FireStartingItems.ContainerCapacity)
                        return false;
                    got.Add(e);
                }
                return true;
            });
            seq = s;
            entries = ok ? got : null;
            return ok;
        }

        // A rag holds RagFuel.OilCapacity; well past it is no rag's.
        private const float MostRagOil = 10f;


        /// <summary>Fees an engine owes, from the guest simulating it: units at the career manager, and the plant's steam and hot water, kg.</summary>
        internal struct FeeMessage
        {
            public uint Car;
            public double Units;
            public float SteamKg, HotKg;
        }

        // The most one message carries: far past any second's fees.
        internal const double MostFeeUnits = 1e6;
        internal const float MostPlantKg = 1e6f;

        internal static byte[] Write(FeeMessage m) => Write(w =>
        {
            w.Write(m.Car);
            w.Write(m.Units);
            w.Write(m.SteamKg);
            w.Write(m.HotKg);
        });

        internal static bool ReadFee(byte[] message, out FeeMessage m)
        {
            var got = default(FeeMessage);
            var ok = Read(message, r =>
            {
                got.Car = r.ReadUInt32();
                got.Units = r.ReadDouble();
                got.SteamKg = r.ReadSingle();
                got.HotKg = r.ReadSingle();
                return got.Car != 0 && !double.IsNaN(got.Units) && got.Units >= 0.0 && got.Units <= MostFeeUnits
                       && Finite(got.SteamKg) && got.SteamKg >= 0f && got.SteamKg <= MostPlantKg
                       && Finite(got.HotKg) && got.HotKg >= 0f && got.HotKg <= MostPlantKg
                       && (got.Units > 0.0 || got.SteamKg > 0f || got.HotKg > 0f);
            });
            m = got;
            return ok;
        }

        // ---- Vector and pose helpers ----

        internal static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    }
}
