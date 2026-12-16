using System.Collections.Generic;
using DV.Simulation.Ports;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal sealed class DriftChestGauge : MonoBehaviour
    {
        private const string ChestPort = "STEAM_CHEST_PRESSURE";

        private static readonly AccessTools.FieldRef<IndicatorPortReader, Port> PortOf =
            AccessTools.FieldRefAccess<IndicatorPortReader, Port>("port");

        // Delegate.CreateDelegate, not AccessTools.MethodDelegate: Unity Mod Manager 0.28.2's Harmony lacks it.
        private static readonly System.Action<IndicatorPortReader, float> Show =
            (System.Action<IndicatorPortReader, float>)System.Delegate.CreateDelegate(typeof(System.Action<IndicatorPortReader, float>),
                AccessTools.Method(typeof(IndicatorPortReader), "OnValueUpdate"));

        private IndicatorPortReader reader;
        private TrainCar car;
        private ReciprocatingSteamEngine engine;
        private float needle = float.NaN;

        /// <summary>Whether this gauge's needle is being set here now, not from its port.</summary>
        internal bool Holding
        {
            get => holding;
            private set
            {
                holding = value;
                if (value) Held.Add(reader);
                else Held.Remove(reader);
            }
        }

        private bool holding;

        /// <summary>The needle's reading now, absolute bar, for the in-game check.</summary>
        internal float Reading => Holding ? needle : PortOf(reader)?.Value ?? 1f;

        private static bool Writing;
        private static readonly HashSet<IndicatorPortReader> Held = new HashSet<IndicatorPortReader>();

        internal static void Attach(IndicatorPortReader reader)
        {
            if (reader == null || string.IsNullOrEmpty(reader.portId) || !reader.portId.EndsWith("." + ChestPort))
                return;
            var car = TrainCar.Resolve(reader.transform);
            if (car == null || car.carLivery == null || !DriftingFittings.CanHaveValve(car.carLivery.id))
                return;
            var gauge = reader.GetComponent<DriftChestGauge>() ?? reader.gameObject.AddComponent<DriftChestGauge>();
            gauge.reader = reader;
            gauge.car = car;
            gauge.engine = null;
#if !PUBLIC_RELEASE
            if (Mathf.Approximately(reader.valueMultiplier, 1f) && Mathf.Approximately(reader.valueOffset, 0f))
                ChestDial.Attach(reader.GetComponent<IndicatorGauge>(), car.transform);
#endif
        }

        /// <summary>Whether the reader's own update should be left out: while this gauge holds the needle.</summary>
        internal static bool Holds(IndicatorPortReader reader)
        {
            return !Writing && Held.Contains(reader);
        }

        private void Update()
        {
            var port = reader != null ? PortOf(reader) : null;
            if (port == null || car == null)
                return;
            if (engine == null)
                engine = EngineDrift.EngineOf(car);
            if (engine == null)
                return;
            var chest = port.Value;
            var state = EngineDrift.Read(car, engine);
            var target = Drifting.GaugeChest(state, chest);
            var off = target - Mathf.Max(1f, chest);
            if (!Holding)
            {
                if (!state.Drifting || off < 0.005f)
                    return;
                Holding = true;
                needle = Mathf.Max(1f, chest);
            }
            needle = Drifting.Needle(needle, target, Time.deltaTime);
            if ((!state.Drifting || off < 0.005f) && Mathf.Abs(needle - target) < 0.005f)
            {
                // The needle is back on the port's reading: the reader has it again.
                Holding = false;
                needle = float.NaN;
                Put(chest);
                return;
            }
            Put(needle);
        }

        private void OnDestroy() => Held.Remove(reader);

        private void Put(float value)
        {
            Writing = true;
            try { Show(reader, value); }
            finally { Writing = false; }
        }
    }

    [HarmonyPatch(typeof(IndicatorPortReader), nameof(IndicatorPortReader.Init))]
    internal static class DriftChestGaugeAttachPatch
    {
        private static void Postfix(IndicatorPortReader __instance) => DriftChestGauge.Attach(__instance);
    }

    [HarmonyPatch(typeof(IndicatorPortReader), "OnValueUpdate")]
    internal static class DriftChestGaugeHoldPatch
    {
        private static bool Prefix(IndicatorPortReader __instance) => !DriftChestGauge.Holds(__instance);
    }
}
