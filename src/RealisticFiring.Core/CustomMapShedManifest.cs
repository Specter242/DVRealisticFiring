using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RealisticFiring.Core
{
    /// <summary>Engine-free 3D point/vector from a custom map manifest (unshifted world meters).</summary>
    public readonly struct ManifestVec3
    {
        public ManifestVec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
            HasValue = true;
        }

        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public bool HasValue { get; }
    }

    /// <summary>A standpipe's track-relative placement and optional precomputed unshifted world point.</summary>
    public sealed class CustomStandOffset
    {
        public float Along { get; set; }
        public float Aside { get; set; }
        public float Turn { get; set; }
        public ManifestVec3 WorldPos { get; set; }
    }

    /// <summary>One stall in a custom map roundhouse.</summary>
    public sealed class CustomStallSpec
    {
        public string Track { get; set; }
        public ManifestVec3 TrackStart { get; set; }
        public string LogicTrackId { get; set; }
        public string TrackObject { get; set; }
        public string DeckEnd { get; set; }
        public CustomStandOffset Steam { get; set; }
        public CustomStandOffset Water { get; set; }
    }

    /// <summary>A custom map roundhouse served by a turntable.</summary>
    public sealed class CustomRoundhouseSpec
    {
        public string Id { get; set; }
        public string Area { get; set; }
        public string TurntableId { get; set; }
        public ManifestVec3 Pivot { get; set; }
        public string RepairStall { get; set; }
        public List<string> StallTracks { get; } = new List<string>();
        public List<CustomStallSpec> Stalls { get; } = new List<CustomStallSpec>();
    }

    /// <summary>An engine-house or shop track not off a turntable.</summary>
    public sealed class CustomShopSpec
    {
        public string Id { get; set; }
        public string Shed { get; set; }
        public string Area { get; set; }
        public string Track { get; set; }
        public ManifestVec3 TrackStart { get; set; }
        public string LogicTrackId { get; set; }
        public string TrackObject { get; set; }
        public bool? Repair { get; set; }
        public CustomStandOffset Steam { get; set; }
        public CustomStandOffset Water { get; set; }
    }

    /// <summary>An authored firewood-crate and rag-tin supply place on a custom map.</summary>
    public sealed class CustomStartingSupplySpec
    {
        public string Id { get; set; }
        public string Area { get; set; }
        public string Track { get; set; }
        public ManifestVec3 TrackStart { get; set; }
        public string LogicTrackId { get; set; }
        public string TrackObject { get; set; }
        public float Along { get; set; }
        public int Side { get; set; }
        public float Aside { get; set; }
        public ManifestVec3 WorldPos { get; set; }
        public float? Yaw { get; set; }
        public ManifestVec3 Firewood { get; set; }
        public ManifestVec3 Rags { get; set; }
    }

    /// <summary>
    /// Engine-free representation of a custom map's <c>realistic-firing.json</c>
    /// manifest (format 1): roundhouse turntables and stalls, shop/service shed
    /// tracks with shop steam and shop water standpipes, and authored firewood
    /// and rag supply sites.
    /// </summary>
    public sealed class CustomMapShedManifest
    {
        public const int SupportedFormat = 1;
        public const string FileName = "realistic-firing.json";

        public int Format { get; set; }
        public string Map { get; set; }
        public List<CustomRoundhouseSpec> Roundhouses { get; } = new List<CustomRoundhouseSpec>();
        public List<CustomShopSpec> Shops { get; } = new List<CustomShopSpec>();
        public List<CustomStartingSupplySpec> StartingSupplies { get; } = new List<CustomStartingSupplySpec>();

        private HashSet<string> shedTrackIds;

        /// <summary>Whether this manifest targets <paramref name="mapName"/>.</summary>
        public bool MatchesMap(string mapName) =>
            !string.IsNullOrWhiteSpace(mapName)
            && !string.IsNullOrWhiteSpace(Map)
            && string.Equals(Map.Trim(), mapName.Trim(), StringComparison.OrdinalIgnoreCase);

        /// <summary>Whether <paramref name="area"/> has any roundhouse in this manifest.</summary>
        public bool HasRoundhouseInArea(string area)
        {
            if (string.IsNullOrWhiteSpace(area))
                return false;
            foreach (var rh in Roundhouses)
                if (string.Equals(rh.Area, area, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>
        /// Whether <paramref name="trackIdOrName"/> matches any roundhouse stall
        /// or shop track in this manifest (comparing both raw IDs and stripped
        /// Mapify <c>[#] </c> names).
        /// </summary>
        public bool IsShedTrackId(string trackIdOrName)
        {
            if (string.IsNullOrWhiteSpace(trackIdOrName))
                return false;
            EnsureIndex();
            return shedTrackIds.Contains(NormalizeTrackName(trackIdOrName));
        }

        /// <summary>Normalizes a track ID or Unity GameObject name (trimming and stripping Mapify's <c>[#] </c> prefix).</summary>
        public static string NormalizeTrackName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var s = value.Trim();
            if (s.StartsWith("[#] ", StringComparison.Ordinal))
                s = s.Substring(4).Trim();
            else if (s.StartsWith("[#]", StringComparison.Ordinal))
                s = s.Substring(3).Trim();
            return s;
        }

        private void EnsureIndex()
        {
            if (shedTrackIds != null)
                return;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string s)
            {
                var n = NormalizeTrackName(s);
                if (n.Length > 0)
                    set.Add(n);
            }

            foreach (var rh in Roundhouses)
            {
                foreach (var t in rh.StallTracks)
                    Add(t);
                foreach (var stall in rh.Stalls)
                {
                    Add(stall.Track);
                    Add(stall.LogicTrackId);
                    Add(stall.TrackObject);
                }
            }
            foreach (var shop in Shops)
            {
                Add(shop.Track);
                Add(shop.LogicTrackId);
                Add(shop.TrackObject);
            }
            shedTrackIds = set;
        }

        /// <summary>
        /// Whether a <c>realistic-firing.json</c> is a map's, by its "map": a
        /// locomotive maker's fit has the same file name (<see cref="MakerFitParser"/>).
        /// </summary>
        public static bool IsMaps(string json)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(json) && new JsonReader(json).ReadValue() is Dictionary<string, object> root
                    && !string.IsNullOrWhiteSpace(ReadString(root, "map")) && !root.ContainsKey("schemaVersion");
            }
            catch (FormatException)
            {
                return false;
            }
        }

        /// <summary>
        /// Parses a <c>realistic-firing.json</c> document. Returns false with a
        /// concise reason when malformed or unsupported.
        /// </summary>
        public static bool TryParse(string json, out CustomMapShedManifest manifest, out string error)
        {
            manifest = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "manifest is empty";
                return false;
            }
            object rootObj;
            try
            {
                var parser = new JsonReader(json);
                rootObj = parser.ReadValue();
                parser.ExpectEnd();
            }
            catch (FormatException e)
            {
                error = "invalid JSON: " + e.Message;
                return false;
            }

            if (!(rootObj is Dictionary<string, object> root))
            {
                error = "manifest root must be a JSON object";
                return false;
            }

            var format = ReadInt(root, "format", 0);
            if (format != SupportedFormat)
            {
                error = $"unsupported manifest format {format} (expected {SupportedFormat})";
                return false;
            }

            var map = ReadString(root, "map");
            if (string.IsNullOrWhiteSpace(map))
            {
                error = "manifest 'map' field is missing or empty";
                return false;
            }

            var result = new CustomMapShedManifest
            {
                Format = format,
                Map = map.Trim()
            };

            if (TryGetList(root, "roundhouses", out var rhList))
            {
                foreach (var item in rhList)
                {
                    if (!(item is Dictionary<string, object> obj))
                        continue;
                    var rh = ParseRoundhouse(obj);
                    if (rh != null)
                        result.Roundhouses.Add(rh);
                }
            }

            if (TryGetList(root, "shops", out var shopList))
            {
                foreach (var item in shopList)
                {
                    if (!(item is Dictionary<string, object> obj))
                        continue;
                    var shop = ParseShop(obj);
                    if (shop != null)
                        result.Shops.Add(shop);
                }
            }

            if (TryGetList(root, "startingSupplies", out var supplyList))
            {
                foreach (var item in supplyList)
                {
                    if (!(item is Dictionary<string, object> obj))
                        continue;
                    var supply = ParseSupply(obj);
                    if (supply != null)
                        result.StartingSupplies.Add(supply);
                }
            }

            manifest = result;
            return true;
        }

        private static CustomRoundhouseSpec ParseRoundhouse(Dictionary<string, object> obj)
        {
            var id = ReadString(obj, "id") ?? ReadString(obj, "turntableId");
            if (string.IsNullOrWhiteSpace(id))
                return null;
            var rh = new CustomRoundhouseSpec
            {
                Id = id.Trim(),
                Area = ReadString(obj, "area") ?? string.Empty,
                TurntableId = ReadString(obj, "turntableId") ?? id.Trim(),
                Pivot = ReadVec3(obj, "pivot"),
                RepairStall = ReadString(obj, "repairStall")
            };
            if (TryGetList(obj, "stallTracks", out var trackList))
            {
                foreach (var t in trackList)
                    if (t is string s && !string.IsNullOrWhiteSpace(s))
                        rh.StallTracks.Add(s.Trim());
            }
            if (TryGetList(obj, "stalls", out var stallList))
            {
                foreach (var item in stallList)
                {
                    if (!(item is Dictionary<string, object> sObj))
                        continue;
                    var stall = ParseStall(sObj);
                    if (stall != null)
                        rh.Stalls.Add(stall);
                }
            }
            return rh.Stalls.Count > 0 ? rh : null;
        }

        private static CustomStallSpec ParseStall(Dictionary<string, object> obj)
        {
            var track = ReadString(obj, "track");
            var logic = ReadString(obj, "logicTrackId");
            var trackObj = ReadString(obj, "trackObject");
            if (string.IsNullOrWhiteSpace(track) && string.IsNullOrWhiteSpace(logic) && string.IsNullOrWhiteSpace(trackObj))
                return null;
            var steam = ParseStandOffset(obj, "steam");
            if (steam == null)
                return null;
            return new CustomStallSpec
            {
                Track = track ?? logic ?? trackObj,
                TrackStart = ReadVec3(obj, "trackStart"),
                LogicTrackId = logic,
                TrackObject = trackObj,
                DeckEnd = ReadString(obj, "deckEnd") ?? "start",
                Steam = steam,
                Water = ParseStandOffset(obj, "water")
            };
        }

        private static CustomShopSpec ParseShop(Dictionary<string, object> obj)
        {
            var id = ReadString(obj, "id");
            var track = ReadString(obj, "track");
            var logic = ReadString(obj, "logicTrackId");
            var trackObj = ReadString(obj, "trackObject");
            if (string.IsNullOrWhiteSpace(track) && string.IsNullOrWhiteSpace(logic) && string.IsNullOrWhiteSpace(trackObj))
                return null;
            var steam = ParseStandOffset(obj, "steam");
            if (steam == null)
                return null;
            return new CustomShopSpec
            {
                Id = string.IsNullOrWhiteSpace(id) ? (track ?? logic ?? trackObj) : id.Trim(),
                Shed = ReadString(obj, "shed"),
                Area = ReadString(obj, "area") ?? string.Empty,
                Track = track ?? logic ?? trackObj,
                TrackStart = ReadVec3(obj, "trackStart"),
                LogicTrackId = logic,
                TrackObject = trackObj,
                Repair = ReadNullableBool(obj, "repair"),
                Steam = steam,
                Water = ParseStandOffset(obj, "water")
            };
        }

        private static CustomStartingSupplySpec ParseSupply(Dictionary<string, object> obj)
        {
            var id = ReadString(obj, "id");
            var track = ReadString(obj, "track");
            var logic = ReadString(obj, "logicTrackId");
            var trackObj = ReadString(obj, "trackObject");
            var worldPos = ReadVec3(obj, "worldPos");
            if (string.IsNullOrWhiteSpace(id))
                return null;
            if (!worldPos.HasValue && string.IsNullOrWhiteSpace(track) && string.IsNullOrWhiteSpace(logic) && string.IsNullOrWhiteSpace(trackObj))
                return null;
            return new CustomStartingSupplySpec
            {
                Id = id.Trim(),
                Area = ReadString(obj, "area") ?? string.Empty,
                Track = track,
                TrackStart = ReadVec3(obj, "trackStart"),
                LogicTrackId = logic,
                TrackObject = trackObj,
                Along = ReadFloat(obj, "along", 0f),
                Side = ReadInt(obj, "side", 0),
                Aside = ReadFloat(obj, "aside", 3.0f),
                WorldPos = worldPos,
                Yaw = ReadNullableFloat(obj, "yaw"),
                Firewood = ReadVec3(obj, "firewood"),
                Rags = ReadVec3(obj, "rags")
            };
        }

        private static CustomStandOffset ParseStandOffset(Dictionary<string, object> parent, string key)
        {
            if (!parent.TryGetValue(key, out var raw) || !(raw is Dictionary<string, object> obj))
                return null;
            return new CustomStandOffset
            {
                Along = ReadFloat(obj, "along", 0f),
                Aside = ReadFloat(obj, "aside", 0f),
                Turn = ReadFloat(obj, "turn", 0f),
                WorldPos = ReadVec3(obj, "worldPos")
            };
        }

        private static bool TryGetList(Dictionary<string, object> obj, string key, out List<object> list)
        {
            if (obj.TryGetValue(key, out var raw) && raw is List<object> found)
            {
                list = found;
                return true;
            }
            list = null;
            return false;
        }

        private static string ReadString(Dictionary<string, object> obj, string key) =>
            obj.TryGetValue(key, out var raw) ? raw as string : null;

        private static int ReadInt(Dictionary<string, object> obj, string key, int fallback) =>
            obj.TryGetValue(key, out var raw) && raw is double d && !double.IsNaN(d) && !double.IsInfinity(d)
                ? (int)Math.Round(d)
                : fallback;

        private static float ReadFloat(Dictionary<string, object> obj, string key, float fallback) =>
            obj.TryGetValue(key, out var raw) && raw is double d && !double.IsNaN(d) && !double.IsInfinity(d)
                ? (float)d
                : fallback;

        private static float? ReadNullableFloat(Dictionary<string, object> obj, string key) =>
            obj.TryGetValue(key, out var raw) && raw is double d && !double.IsNaN(d) && !double.IsInfinity(d)
                ? (float?)d
                : null;

        private static bool? ReadNullableBool(Dictionary<string, object> obj, string key) =>
            obj.TryGetValue(key, out var raw) && raw is bool b ? (bool?)b : null;

        private static ManifestVec3 ReadVec3(Dictionary<string, object> obj, string key)
        {
            if (!TryGetList(obj, key, out var list) || list.Count != 3)
                return default;
            if (list[0] is double x && list[1] is double y && list[2] is double z
                && !double.IsNaN(x) && !double.IsNaN(y) && !double.IsNaN(z)
                && !double.IsInfinity(x) && !double.IsInfinity(y) && !double.IsInfinity(z))
                return new ManifestVec3((float)x, (float)y, (float)z);
            return default;
        }

        // Minimal RFC-8259 JSON reader so RealisticFiring.Core remains dependency-free.
        private sealed class JsonReader
        {
            private readonly string text;
            private int pos;

            public JsonReader(string text)
            {
                this.text = text;
            }

            public void ExpectEnd()
            {
                SkipWs();
                if (pos < text.Length)
                    throw new FormatException($"unexpected trailing character '{text[pos]}' at {pos}");
            }

            public object ReadValue()
            {
                SkipWs();
                if (pos >= text.Length)
                    throw new FormatException("unexpected end of JSON");
                switch (text[pos])
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadStringToken();
                    case 't': return ReadLiteral("true", true);
                    case 'f': return ReadLiteral("false", false);
                    case 'n': return ReadLiteral("null", null);
                    default:
                        if (text[pos] == '-' || (text[pos] >= '0' && text[pos] <= '9'))
                            return ReadNumber();
                        throw new FormatException($"unexpected character '{text[pos]}' at {pos}");
                }
            }

            private Dictionary<string, object> ReadObject()
            {
                pos++; // '{'
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWs();
                if (pos < text.Length && text[pos] == '}')
                {
                    pos++;
                    return dict;
                }
                while (true)
                {
                    SkipWs();
                    if (pos >= text.Length || text[pos] != '"')
                        throw new FormatException($"expected property name at {pos}");
                    var key = ReadStringToken();
                    SkipWs();
                    if (pos >= text.Length || text[pos] != ':')
                        throw new FormatException($"expected ':' after '{key}' at {pos}");
                    pos++;
                    dict[key] = ReadValue();
                    SkipWs();
                    if (pos >= text.Length)
                        throw new FormatException("unterminated object");
                    if (text[pos] == '}')
                    {
                        pos++;
                        return dict;
                    }
                    if (text[pos] != ',')
                        throw new FormatException($"expected ',' or '}}' at {pos}");
                    pos++;
                }
            }

            private List<object> ReadArray()
            {
                pos++; // '['
                var list = new List<object>();
                SkipWs();
                if (pos < text.Length && text[pos] == ']')
                {
                    pos++;
                    return list;
                }
                while (true)
                {
                    list.Add(ReadValue());
                    SkipWs();
                    if (pos >= text.Length)
                        throw new FormatException("unterminated array");
                    if (text[pos] == ']')
                    {
                        pos++;
                        return list;
                    }
                    if (text[pos] != ',')
                        throw new FormatException($"expected ',' or ']' at {pos}");
                    pos++;
                }
            }

            private string ReadStringToken()
            {
                pos++; // '"'
                var sb = new StringBuilder();
                while (pos < text.Length)
                {
                    var c = text[pos++];
                    if (c == '"')
                        return sb.ToString();
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (pos >= text.Length)
                        throw new FormatException("unterminated escape");
                    var esc = text[pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 > text.Length)
                                throw new FormatException("short unicode escape");
                            var hex = text.Substring(pos, 4);
                            if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                                throw new FormatException($"bad unicode escape '\\u{hex}'");
                            sb.Append((char)code);
                            pos += 4;
                            break;
                        default:
                            throw new FormatException($"unknown escape '\\{esc}'");
                    }
                }
                throw new FormatException("unterminated string");
            }

            private double ReadNumber()
            {
                var start = pos;
                if (text[pos] == '-')
                    pos++;
                while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9')
                    pos++;
                if (pos < text.Length && text[pos] == '.')
                {
                    pos++;
                    while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9')
                        pos++;
                }
                if (pos < text.Length && (text[pos] == 'e' || text[pos] == 'E'))
                {
                    pos++;
                    if (pos < text.Length && (text[pos] == '+' || text[pos] == '-'))
                        pos++;
                    while (pos < text.Length && text[pos] >= '0' && text[pos] <= '9')
                        pos++;
                }
                var slice = text.Substring(start, pos - start);
                if (!double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    throw new FormatException($"bad number '{slice}' at {start}");
                return value;
            }

            private object ReadLiteral(string literal, object value)
            {
                if (pos + literal.Length > text.Length || string.CompareOrdinal(text, pos, literal, 0, literal.Length) != 0)
                    throw new FormatException($"expected '{literal}' at {pos}");
                pos += literal.Length;
                return value;
            }

            private void SkipWs()
            {
                while (pos < text.Length)
                {
                    var c = text[pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                        pos++;
                    else
                        break;
                }
            }
        }
    }
}
