using System.Runtime.CompilerServices;
using DV.JObjectExtstensions;
using HarmonyLib;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;

namespace RealisticFiring.Sim
{
 internal sealed class EngineBlow
    {
        private const string SaveKey = "rfCylinderBlow";

        private static readonly ConditionalWeakTable<ReciprocatingSteamEngine, EngineBlow> Engines =
            new ConditionalWeakTable<ReciprocatingSteamEngine, EngineBlow>();

        private static readonly AccessTools.FieldRef<ReciprocatingSteamEngine, float> WaterDamageMeter =
            AccessTools.FieldRefAccess<ReciprocatingSteamEngine, float>("waterInCylindersDamageMeter");

        private float meterBefore;
        private float priming;
        private float? mirrored;

        public CylinderBlow Model { get; } = new CylinderBlow();

        /// <summary>The wear last logged with its causes (#230).</summary>
        internal float ReportedWear { get; set; }

        /// <summary>Whether the wear is on: the setting, as the host has it on a guest.</summary>
        public static bool Enabled => Main.Settings == null || Main.Settings.CylinderWear;

        /// <summary>The wear the cylinders leak by: the host's on a multiplayer guest, none with the setting off.</summary>
        public float Effective => mirrored ?? (Enabled ? Model.Wear : 0f);

        public static EngineBlow Of(ReciprocatingSteamEngine engine) => Engines.GetValue(engine, _ => new EngineBlow());

        public static bool TryGet(ReciprocatingSteamEngine engine, out EngineBlow blow)
        {
            blow = null;
            return engine != null && Engines.TryGetValue(engine, out blow);
        }

        /// <summary>The wear <paramref name="engine"/>'s cylinders leak by now, 0 to 1.</summary>
        public static float EffectiveOf(ReciprocatingSteamEngine engine) => TryGet(engine, out var blow) ? blow.Effective : 0f;

        /// <summary>On a multiplayer guest: the host's wear, as it leaks (none with the host's setting off).</summary>
        internal void Mirror(float wear) => mirrored = float.IsNaN(wear) ? 0f : UnityEngine.Mathf.Clamp01(wear);

        /// <summary>Before the stock engine's tick: its water-damage meter, to see what priming adds to it.</summary>
        internal void BeforeTick(ReciprocatingSteamEngine engine) => meterBefore = WaterDamageMeter(engine);

        /// <summary>After it: the rise, kept until the boiler rig takes it (<see cref="TakePriming"/>).</summary>
        internal void AfterTick(ReciprocatingSteamEngine engine)
        {
            var rise = WaterDamageMeter(engine) - meterBefore;
            if (rise > 0f && !float.IsNaN(rise))
                priming += rise;
        }

        /// <summary>What priming has added to the game's meter since last asked.</summary>
        internal float TakePriming()
        {
            var taken = priming;
            priming = 0f;
            return taken;
        }

        internal static void Save(ReciprocatingSteamEngine engine, JObject data)
        {
            if (data != null && TryGet(engine, out var blow) && blow.Model.Wear > 0f)
                data.SetFloat(SaveKey, blow.Model.Wear);
        }

        internal static void Load(ReciprocatingSteamEngine engine, JObject data)
        {
            if (engine == null)
                return;
            var wear = data != null ? data.GetFloat(SaveKey) ?? 0f : 0f;
            if (wear > 0f || TryGet(engine, out _))
            {
                var blow = Of(engine);
                blow.Model.Restore(wear);
                blow.ReportedWear = blow.Model.Wear;
            }
        }
    }
}
