using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The S282's and S060's model files, read off the main thread as the mod
    /// loads: 0.3 to 2 MB of JSON each, 20 to 330 ms of a frame when a cab
    /// first asked (tracker #436). Only plain data is made there; every mesh
    /// is still made on the main thread. One wanted before it is ready is
    /// waited for, or read at once where it is not yet begun. One that cannot
    /// be read fails as it is asked for, as if read then.
    /// </summary>
    internal static class ModelFiles
    {
        private static readonly Dictionary<string, Lazy<object>> Early = new Dictionary<string, Lazy<object>>();

        /// <summary>Starts reading; call once, as the mod loads.</summary>
        internal static void Preload()
        {
            Add(S282CabFittingsModel.ModelFile, S282CabFittingsModel.LoadFromFile);
            Add(S282ManifoldModel.OnePersonModelFile, S282ManifoldModel.LoadFromFile);
            Add(S282ManifoldModel.ModelFile, S282ManifoldModel.LoadFromFile);
            Add(S282InjectorCab.ModelFile, S282InjectorData.Read);
            Add(S282SecondAirPump.ModelFile, S282SecondAirPump.Read);
            Add(S282OilTenderData.TenderFile, path => S282OilTenderData.Read(path, false));
            Add(S282OilTenderData.BunkerFile, path => S282OilTenderData.Read(path, true));
            var files = new List<Lazy<object>>(Early.Values);
#if PUBLIC_RELEASE
            const bool imperial = false;
#else
            var imperial = ShownUnits.Readout.Imperial;
#endif
            InBackground(() =>
            {
                foreach (var file in files)
                {
                    try { _ = file.Value; }
                    catch (Exception) { /* Kept, and thrown to the cab that asks. */ }
                }
                DialFaces.DrawEarly(imperial);
            });
        }

        private static void Add(string file, Func<string, object> read)
        {
            var path = Path.Combine(Main.Mod.Path, file);
            Early[file] = new Lazy<object>(() => read(path), LazyThreadSafetyMode.ExecutionAndPublication);
        }

        /// <summary>
        /// A model file of the mod's, read early or now; throws what reading it
        /// threw. Its caller keeps it: the next ask reads it again.
        /// </summary>
        internal static T Take<T>(string file, Func<string, T> read) where T : class
        {
            if (!Early.TryGetValue(file, out var early))
                return read(Path.Combine(Main.Mod.Path, file));
            Early.Remove(file);
            return (T)early.Value;
        }

        /// <summary>Runs <paramref name="work"/>, which may touch nothing of Unity's but its plain structs, behind the game.</summary>
        internal static void InBackground(Action work) =>
            new Thread(() =>
            {
                try { work(); }
                catch (Exception) { /* Done again, and reported, on the main thread when it is wanted. */ }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "RealisticFiring early work" }.Start();

        /// <summary>
        /// Parses a model file. Not by JsonConvert: the game gives that its
        /// Unity converters and every mod's, which these files do not need,
        /// are half as slow again, and are set up through Unity.
        /// </summary>
        internal static T Parse<T>(string path)
        {
            using (var reader = new JsonTextReader(new StreamReader(path)))
                return JsonSerializer.Create(new JsonSerializerSettings { CheckAdditionalContent = true }).Deserialize<T>(reader);
        }
    }

    /// <summary>
    /// Rows of numbers ([[x, y, z], ...]) straight into Unity's vectors or
    /// colors: an array for each vertex was most of a model's memory, for the
    /// garbage collector to walk all session. Each row must have its count of
    /// finite numbers.
    /// </summary>
    internal sealed class VectorRows : JsonConverter
    {
        public override bool CanConvert(Type type) => type == typeof(Vector3[]) || type == typeof(Vector2[]) || type == typeof(Color[]);

        public override bool CanWrite => false;

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();

        public override object ReadJson(JsonReader reader, Type type, object existing, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null)
                return null;
            if (type == typeof(Vector3[]))
                return Rows(reader, 3, n => new Vector3(n[0], n[1], n[2]));
            if (type == typeof(Vector2[]))
                return Rows(reader, 2, n => new Vector2(n[0], n[1]));
            return Rows(reader, 4, n => new Color(n[0], n[1], n[2], n[3]));
        }

        private static T[] Rows<T>(JsonReader reader, int width, Func<float[], T> make)
        {
            var rows = new List<T>();
            var row = new float[width];
            if (reader.TokenType != JsonToken.StartArray)
                throw Bad();
            while (reader.Read() && reader.TokenType == JsonToken.StartArray)
            {
                for (var i = 0; i < width; i++)
                {
                    row[i] = (float)(reader.ReadAsDouble() ?? throw Bad());
                    if (float.IsNaN(row[i]) || float.IsInfinity(row[i]))
                        throw Bad();
                }
                if (!reader.Read() || reader.TokenType != JsonToken.EndArray)
                    throw Bad();
                rows.Add(make(row));
            }
            if (reader.TokenType != JsonToken.EndArray)
                throw Bad();
            return rows.ToArray();
        }

        private static Exception Bad() => new InvalidDataException("Invalid model coordinate");
    }
}
