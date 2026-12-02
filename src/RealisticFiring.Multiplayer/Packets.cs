using System;
using System.IO;
using System.Linq;
using MPAPI.Interfaces.Packets;
using MPAPI.Util;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Multiplayer
{
    /// <summary>
    /// The format of the packets below. One more whenever a byte of any of
    /// them changes: the settings a guest says at join carry it
    /// (<see cref="Integration.Shape"/>), so two builds of one version that
    /// read each other's packets differently don't play together.
    /// 2: a snapshot's GUID, the fittings' parts always written, and the
    /// snapshot floor (2026-12-02); builds before it said none.
    /// 3: host session settings override (2026-12-02); guests inherit the
    /// host's gameplay settings for the session instead of being kicked.
    /// </summary>
    internal static class PacketWire
    {
        public const int Version = 3;
    }

    /// <summary>
    /// The host's authoritative sim-shaping session flags and live gameplay
    /// settings (<see cref="HostGameplaySettings"/>), sent on join ahead of
    /// trainset spawns and whenever a live gameplay setting changes mid-session.
    /// </summary>
    public sealed class SessionSettingsPacket : ISerializablePacket
    {
        /// <summary>Exact wire size in bytes: session (2) + live (1) + shovelful (4) + seq (2).</summary>
        public const int WireBytes = sizeof(ushort) + sizeof(byte) + sizeof(float) + sizeof(ushort);

        public HostGameplaySettings Settings;

        /// <summary>One more each time the host sends (wrapping), as <see cref="HudPolicyPacket.Seq"/>.</summary>
        public ushort Seq;

        /// <summary>False when <see cref="Deserialize"/> saw a truncated, oversized, or out-of-range payload.</summary>
        public bool Valid = true;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write((ushort)Settings.Session);
            writer.Write((byte)Settings.Live);
            writer.Write(Settings.Shovelful);
            writer.Write(Seq);
        }

        public void Deserialize(BinaryReader reader)
        {
            Valid = false;
            Settings = default;
            Seq = 0;
            if (reader.BaseStream.Length - reader.BaseStream.Position != WireBytes)
                return;
            var sessionBits = reader.ReadUInt16();
            var liveBits = reader.ReadByte();
            var shovelful = reader.ReadSingle();
            var seq = reader.ReadUInt16();
            if (!HostGameplaySettings.IsValidWire(sessionBits, liveBits, shovelful))
                return;
            Settings = new HostGameplaySettings((SessionFlags)sessionBits, (LiveSettingsFlags)liveBits, shovelful);
            Seq = seq;
            Valid = true;
        }
    }

    /// <summary>
    /// The host's live session rules, sent reliably on join and whenever one
    /// changes: its display rule, and whether the lighter lights a cold coal
    /// bed (the host's sim decides; a guest's lighter follows it).
    /// </summary>
    public sealed class HudPolicyPacket : ISerializablePacket
    {
        public bool Hidden;
        public bool LighterLightsCoal;

        /// <summary>
        /// One more each time the host sends its rule (wrapping): the
        /// Multiplayer mod delivers reliably but not in order, so two quick
        /// changes could land reversed (audit 2026-11-09).
        /// </summary>
        public ushort Seq;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Hidden);
            writer.Write(Seq);
            writer.Write(LighterLightsCoal);
        }

        public void Deserialize(BinaryReader reader)
        {
            Hidden = reader.ReadBoolean();
            Seq = reader.ReadUInt16();
            LighterLightsCoal = reader.ReadBoolean();
        }
    }

    /// <summary>
    /// Whether the host's engines have their brick arches, over-fire jets,
    /// and the S282's stoker, feed pump, and booster (Upgrades.Fittings),
    /// sent reliably on join and whenever it changes: a client's own setting
    /// and save do not count in the host's game.
    /// </summary>
    public sealed class FittingsPacket : ISerializablePacket
    {
        public bool Arch;

        /// <summary>One more each time the host sends (wrapping), as <see cref="HudPolicyPacket.Seq"/>.</summary>
        public ushort Seq;

        /// <summary>Whether the host's engines have their over-fire jets.</summary>
        public bool Jets;

        /// <summary>Whether the host's S282s have their stoker.</summary>
        public bool Stoker;

        /// <summary>Whether the host's S282s have their feed pump.</summary>
        public bool FeedPump;

        /// <summary>Whether the host's S282s have their booster.</summary>
        public bool Booster;

        /// <summary>Whether the host's S282s and S060s have their snifting valves.</summary>
        public bool Snifting;

        /// <summary>Whether the host's S282s and S060s have their drifting valve.</summary>
        public bool DriftingValve;

        /// <summary>Whether the host's S282s and S060s have their by-pass valves.</summary>
        public bool ByPass;

        /// <summary>Whether the host's coal-fired engines have their automatic fire door.</summary>
        public bool AutoFireDoor;

        /// <summary>Whether the host upgrades locomotives individually rather than fleet-wide.</summary>
        public bool PerLocomotive;

        /// <summary>The host's wrapping <c>Upgrades.Fittings.Version</c>, for ordering against per-car mirror snapshots.</summary>
        public ushort HostVersion;

        /// <summary>Maximum per-car fitting entries carried in one packet.</summary>
        public const int MaxCarFittings = 512;

        /// <summary>When <see cref="PerLocomotive"/> is true: each spawned upgradable locomotive's network ID and effective upgrade mask.</summary>
        public (ushort Car, ushort Mask)[] CarFittings = new (ushort, ushort)[0];

        /// <summary>Whether the host's S282s are converted to oil (fleet-wide); written after the rest, so an older reader stops before it.</summary>
        public bool OilBurner;

        /// <summary>
        /// In either scope: the host's upgradable locomotives by GUID, with how each S282 is built. A guest has
        /// them before it spawns the cars, when no network ID of theirs resolves. Written last, as
        /// <see cref="OilBurner"/> was.
        /// </summary>
        public HostLocomotive[] Locomotives = new HostLocomotive[0];

        /// <summary>
        /// Which part of the host's word this is, from 0, of how many: a fleet of more than a packet carries
        /// (<see cref="MaxCarFittings"/>, <see cref="HostLocomotives.Max"/>) comes in parts, alike but for their
        /// cars and all of one <see cref="Seq"/>, and is taken once all are here. Always written, after the rest,
        /// so a packet cut short is never a whole word: it reads as of no parts, and none is taken from it.
        /// </summary>
        public ushort Part;
        public ushort Parts = 1;

        /// <summary>This word in the parts it is sent in: itself if one carries it. Split once its <see cref="Seq"/> is set.</summary>
        internal FittingsPacket[] Split()
        {
            var count = System.Math.Min(HostLocomotives.MaxParts, System.Math.Max(
                WordParts<HostLocomotive>.Needed(Locomotives?.Length ?? 0, HostLocomotives.Max),
                WordParts<(ushort, ushort)>.Needed(PerLocomotive ? CarFittings?.Length ?? 0 : 0, MaxCarFittings)));
            if (count == 1)
                return new[] { this };
            var parts = new FittingsPacket[count];
            for (var i = 0; i < count; i++)
            {
                parts[i] = (FittingsPacket)MemberwiseClone();
                parts[i].Part = (ushort)i;
                parts[i].Parts = (ushort)count;
                parts[i].CarFittings = WordParts<(ushort Car, ushort Mask)>.Slice(CarFittings, i, MaxCarFittings);
                parts[i].Locomotives = WordParts<HostLocomotive>.Slice(Locomotives, i, HostLocomotives.Max);
            }
            return parts;
        }

        /// <summary>The word whose parts, in order, these are.</summary>
        internal static FittingsPacket Join(System.Collections.Generic.IReadOnlyList<FittingsPacket> parts)
        {
            if (parts.Count == 1)
                return parts[0];
            var whole = (FittingsPacket)parts[0].MemberwiseClone();
            whole.Part = 0;
            whole.Parts = 1;
            whole.CarFittings = parts.SelectMany(p => p.CarFittings).ToArray();
            whole.Locomotives = parts.SelectMany(p => p.Locomotives).ToArray();
            return whole;
        }

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Arch);
            writer.Write(Seq);
            writer.Write(Jets);
            writer.Write(Stoker);
            writer.Write(FeedPump);
            writer.Write(Booster);
            writer.Write(Snifting);
            writer.Write(DriftingValve);
            writer.Write(ByPass);
            writer.Write(AutoFireDoor);
            writer.Write(PerLocomotive);
            writer.Write(HostVersion);
            var count = PerLocomotive && CarFittings != null ? System.Math.Min(CarFittings.Length, MaxCarFittings) : 0;
            writer.Write((ushort)count);
            for (var i = 0; i < count; i++)
            {
                writer.Write(CarFittings[i].Car);
                writer.Write(CarFittings[i].Mask);
            }
            writer.Write(OilBurner);
            HostLocomotives.Write(writer, Locomotives);
            writer.Write(Part);
            writer.Write(Parts);
        }

        public void Deserialize(BinaryReader reader)
        {
            if (reader.BaseStream.Length - reader.BaseStream.Position < 3)
            {
                Arch = false;
                Seq = 0;
                CarFittings = new (ushort, ushort)[0];
                Locomotives = new HostLocomotive[0];
                Part = 0;
                Parts = 0;
                return;
            }
            var whole = true;
            Arch = reader.ReadBoolean();
            Seq = reader.ReadUInt16();
            Jets = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            Stoker = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            FeedPump = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            Booster = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            Snifting = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            DriftingValve = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            ByPass = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            AutoFireDoor = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            PerLocomotive = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            HostVersion = reader.BaseStream.Position + 2 <= reader.BaseStream.Length ? reader.ReadUInt16() : (ushort)0;
            if (reader.BaseStream.Position + 2 <= reader.BaseStream.Length)
            {
                var count = reader.ReadUInt16();
                whole = count <= MaxCarFittings;
                if (!whole)
                    count = 0;
                var list = new (ushort, ushort)[count];
                var read = 0;
                for (var i = 0; i < count && reader.BaseStream.Position + 4 <= reader.BaseStream.Length; i++)
                {
                    list[i] = (reader.ReadUInt16(), reader.ReadUInt16());
                    read++;
                }
                whole &= read == count;
                CarFittings = read == count ? list : new (ushort, ushort)[0];
            }
            else
            {
                CarFittings = new (ushort, ushort)[0];
            }
            OilBurner = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
            whole &= HostLocomotives.TryRead(reader, out Locomotives);
            // Cut short anywhere, or claiming too many: no part of any word, rather than a whole one of what it has.
            whole &= reader.BaseStream.Length - reader.BaseStream.Position == 2 * sizeof(ushort);
            Part = whole ? reader.ReadUInt16() : (ushort)0;
            Parts = whole ? reader.ReadUInt16() : (ushort)0;
            if (Parts > HostLocomotives.MaxParts)
                Parts = 0;
        }
    }

    /// <summary>A joining client's mod version and the settings that shape its locos.</summary>
    public sealed class HelloPacket : ISerializablePacket
    {
        public string Version = "";
        public string Shape = "";

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Version ?? "");
            writer.Write(Shape ?? "");
        }

        /// <summary>The most of each the host keeps, in characters: it shows them on its screen.</summary>
        public const int MaxVersion = 32;
        public const int MaxShape = 1024;

        public void Deserialize(BinaryReader reader)
        {
            Version = Clean(reader.ReadString(), MaxVersion);
            Shape = Clean(reader.ReadString(), MaxShape);
        }

        // A guest's text, cut to length and with nothing but printable
        // characters, before the host logs it or shows it.
        internal static string Clean(string text, int most)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            var kept = new System.Text.StringBuilder(System.Math.Min(text.Length, most));
            foreach (var c in text)
            {
                if (kept.Length >= most)
                    break;
                kept.Append(char.IsControl(c) ? ' ' : c);
            }
            return kept.ToString();
        }
    }

    /// <summary>Something a client does to a loco's fire, for the host to carry out.</summary>
    public sealed class FireActionPacket : ISerializablePacket
    {
        public ushort Car;
        public byte Action;
        public sbyte Zone = -1;
        public sbyte Direction = -1;
        public float Value;

        /// <summary>
        /// One more for each action this client sends (wrapping), so the host
        /// can tell a hand pump's On from the Off that followed it when they
        /// land the other way round (audit 2026-11-09).
        /// </summary>
        public ushort Seq;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Car);
            writer.Write(Action);
            writer.Write(Zone);
            writer.Write(Direction);
            writer.Write(Value);
            writer.Write(Seq);
        }

        public void Deserialize(BinaryReader reader)
        {
            Car = reader.ReadUInt16();
            Action = reader.ReadByte();
            Zone = reader.ReadSByte();
            Direction = reader.ReadSByte();
            Value = reader.ReadSingle();
            Seq = reader.ReadUInt16();
        }
    }

    /// <summary>A notice from the host for one player, shown under the crosshair.</summary>
    public sealed class NoticePacket : ISerializablePacket
    {
        public string Text = "";

        public void Serialize(BinaryWriter writer) => writer.Write(Text ?? "");

        public void Deserialize(BinaryReader reader) => Text = reader.ReadString();
    }

    /// <summary>The host's state of a loco's fire and boiler fittings, for clients' views of it.</summary>
    public sealed class SnapshotPacket : ISerializablePacket
    {
        public ushort Car;

        /// <summary>
        /// One more for each snapshot the host sends, of any car (wrapping):
        /// they go unreliably, and reliably but unordered, so an older one can
        /// land after a newer (<see cref="SnapshotOrder"/>). Ahead of the
        /// length, so a build without it reads no state at all, not a wrong one.
        /// </summary>
        public uint Sequence;

        /// <summary>
        /// The car's own GUID: its network ID is another's once it is gone, and a snapshot of it can land after
        /// that. As the Multiplayer mod gives it to the guest's car, so the empty one for a text that is none.
        /// Ahead of the length too, and always this long.
        /// </summary>
        public Guid CarGuid;

        /// <summary>A car's GUID as the Multiplayer mod hands it on: the empty one for a text that is none. Null for a car without any: one not built yet, or deleted.</summary>
        internal static Guid? GuidOf(string carGuid) =>
            string.IsNullOrEmpty(carGuid) ? (Guid?)null : Guid.TryParse(carGuid, out var guid) ? guid : Guid.Empty;

        public byte[] Data = new byte[0];

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Car);
            writer.Write(Sequence);
            writer.Write(CarGuid.ToByteArray());
            writer.Write(Data?.Length ?? 0);
            if (Data != null)
                writer.Write(Data);
        }

        /// <summary>The most a snapshot carries, in bytes; a loco's is a few hundred.</summary>
        public const int MaxData = 16 * 1024;

        public void Deserialize(BinaryReader reader)
        {
            Car = reader.ReadUInt16();
            Sequence = reader.ReadUInt32();
            CarGuid = Guid.Empty;
            Data = new byte[0];
            var guid = reader.ReadBytes(16);
            if (guid.Length < 16 || reader.BaseStream.Length - reader.BaseStream.Position < sizeof(int))
                return;
            CarGuid = new Guid(guid);
            // A length out of range, or fewer bytes than it claims, is
            // dropped whole rather than read on into what follows.
            var length = reader.ReadInt32();
            var data = length >= 0 && length <= MaxData ? reader.ReadBytes(length) : null;
            Data = data != null && data.Length == length ? data : new byte[0];
        }
    }

    /// <summary>
    /// How many snapshots the host has sent, of any car (<see cref="SnapshotPacket.Sequence"/>), ahead of every
    /// car it sends to be spawned and in order with it: a car spawned after it shows none of those
    /// (<see cref="SnapshotOrder"/>). Not among the fittings, which go only ahead of a locomotive they are for.
    /// </summary>
    public sealed class SnapshotFloorPacket : ISerializablePacket
    {
        /// <summary>The last snapshot's <see cref="SnapshotPacket.Sequence"/>; null for a packet cut short.</summary>
        public uint? Sequence;

        public void Serialize(BinaryWriter writer) => writer.Write(Sequence.GetValueOrDefault());

        public void Deserialize(BinaryReader reader) =>
            Sequence = reader.BaseStream.Length - reader.BaseStream.Position == sizeof(uint) ? reader.ReadUInt32() : (uint?)null;
    }

    /// <summary>Something the host's fire did, for the players near the loco.</summary>
    /// <summary>
    /// An automatic fire door's air (<see cref="Core.AutoFireDoorAir"/>): a
    /// guest's to the host, and the host's or a guest's from the host to every
    /// player, who hears it unless it was their own (<see cref="Source"/>).
    /// <see cref="Seq"/> counts each player's, so a press and its release
    /// landing the other way round leave no hiss on.
    /// </summary>
    public sealed class DoorAirPacket : ISerializablePacket
    {
        public ushort Car;
        public byte Air;
        public ushort Seq;
        public byte Source;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Car);
            writer.Write(Air);
            writer.Write(Seq);
            writer.Write(Source);
        }

        public void Deserialize(BinaryReader reader)
        {
            Car = reader.ReadUInt16();
            Air = reader.ReadByte();
            Seq = reader.ReadUInt16();
            Source = reader.ReadByte();
        }
    }

    public sealed class FireEventPacket : ISerializablePacket
    {
        public ushort Car;
        public byte Event;
        public float Value;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Car);
            writer.Write(Event);
            writer.Write(Value);
        }

        public void Deserialize(BinaryReader reader)
        {
            Car = reader.ReadUInt16();
            Event = reader.ReadByte();
            Value = reader.ReadSingle();
        }
    }

 public sealed class StandPlugPacket : ISerializablePacket
    {
        /// <summary>The longest stand key read, in characters; a stand's is under 40.</summary>
        public const int MaxStand = 128;

        public string Stand = "";
        public byte Place;
        public byte Holder;
        public ushort Car;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
        public bool Settled;
        public bool PoseOnly;

        /// <summary>The sender's count of its word on this stand's plug (<c>PlugReport.Seq</c>).</summary>
        public ushort Seq;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Stand ?? "");
            writer.Write(Seq);
            writer.Write(Place);
            writer.Write(Holder);
            writer.Write(Car);
            writer.WriteVector3(Position);
            writer.WriteQuaternion(Rotation);
            writer.Write((byte)((Settled ? 1 : 0) | (PoseOnly ? 2 : 0)));
        }

        public void Deserialize(BinaryReader reader)
        {
            Stand = reader.ReadString();
            Seq = reader.ReadUInt16();
            Place = reader.ReadByte();
            Holder = reader.ReadByte();
            Car = reader.ReadUInt16();
            Position = reader.ReadVector3();
            Rotation = reader.ReadQuaternion();
            var flags = reader.ReadByte();
            Settled = (flags & 1) != 0;
            PoseOnly = (flags & 2) != 0;
        }
    }

    /// <summary>How far a shed stand's valve is open, 0 shut to 1, from a client to the host or from the host to clients.</summary>
    public sealed class StandValvePacket : ISerializablePacket
    {
        public string Stand = "";
        public float Value;

        /// <summary>The sender's count of its word on this stand's valve, as a plug's.</summary>
        public ushort Seq;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Stand ?? "");
            writer.Write(Seq);
            writer.Write(Value);
        }

        public void Deserialize(BinaryReader reader)
        {
            Stand = reader.ReadString();
            Seq = reader.ReadUInt16();
            Value = reader.ReadSingle();
        }
    }
}
