using System.Collections.Generic;
using System.Reflection;
using DV.VFX;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
    internal sealed partial class ChimneyPlume
    {
        private static readonly int LocalStrength = Shader.PropertyToID("_PlumeLocalStrength");
        private static readonly int LocalPlaces = Shader.PropertyToID("_PlumeLocalPlaces");
        private static readonly int LocalColors = Shader.PropertyToID("_PlumeLocalColors");

        // Both renderers use the same sources. Slot zero follows the fire door.
        // The other two follow the brightest pools of light near the smoke.
        internal float LocalLightStrength { get; private set; }
        internal Vector4[] LocalLightPlaces { get; } = new Vector4[3];
        internal Vector4[] LocalLightColors { get; } = new Vector4[3];
        private Fire localFire;
        private Transform fireInterior;
        private float nextSelection;
        private Lamp firstLamp, secondLamp;

        private void UpdateLocalLights()
        {
            var strength = StackHost.Settings.LocalSmokeLighting
                ? Twilight.LocalLight(PlumeWeather.Daylight) : 0f;
            if (strength > 0f)
            {
                var interior = car.loadedInterior != null ? car.loadedInterior.transform : null;
                if (fireInterior != interior)
                {
                    fireInterior = interior;
                    localFire = interior != null ? interior.GetComponentInChildren<Fire>() : null;
                }
                var opening = fireDoor != null ? fireDoor.Value : 0f;
                Sample(0, localFire != null ? localFire.bounceLight : null, Vector3.zero, 16f,
                    0.9f * Twilight.FireDoorLight(fireNow.FireOn, opening));

                if (Time.unscaledTime >= nextSelection)
                {
                    nextSelection = Time.unscaledTime + 0.3f;
                    SelectLamps();
                }
                UpdateLamp(1, ref firstLamp);
                UpdateLamp(2, ref secondLamp);
                if (LocalLightColors[0] == Vector4.zero && LocalLightColors[1] == Vector4.zero && LocalLightColors[2] == Vector4.zero)
                    strength = 0f;
            }
            if (strength == 0f && LocalLightStrength == 0f)
                return;
            LocalLightStrength = strength;
            foreach (var material in puffMaterials.Values)
            {
                if (material == null || !material.HasProperty(LocalStrength))
                    continue;
                material.SetFloat(LocalStrength, strength);
                if (strength > 0f)
                {
                    material.SetVectorArray(LocalPlaces, LocalLightPlaces);
                    material.SetVectorArray(LocalColors, LocalLightColors);
                }
            }
        }

        // Read the game's live scenery registry without scanning the scene.
        // If the registry changes shape, retain firelight alone.
        private static readonly FieldInfo Controllers = typeof(SpriteLightsSystem)
            .GetField("controllers", BindingFlags.Instance | BindingFlags.NonPublic);

        private void SelectLamps()
        {
            var stack = StackTop;
            var camera = PlayerManager.ActiveCamera;
            var system = SpriteLightsSystem.Instance;
            if (camera == null || (camera.transform.position - stack).sqrMagnitude > 150f * 150f
                || system == null || !(Controllers?.GetValue(system) is List<GeneratedLightsController> controllers))
            {
                firstLamp.Target = secondLamp.Target = null;
                return;
            }

            // Favor lamps under the first few seconds of the trailing plume.
            var trail = Vector3.ClampMagnitude((airVelocity - stackVelocity) * 2f, 24f);
            float length2 = Mathf.Max(0.01f, trail.sqrMagnitude);
            Light best = null, next = null;
            float high = 0f, low = 0f;
            foreach (var group in controllers)
            {
                if (group == null || !group.isActiveAndEnabled || group.lightPairs == null)
                    continue;
                foreach (var pair in group.lightPairs)
                {
                    var lamp = pair.realLight;
                    // A real light can appear in more than one controller.
                    if (lamp == null || lamp == best || lamp == next || !lamp.isActiveAndEnabled || lamp.intensity <= 0f)
                        continue;
                    var offset = lamp.transform.position - stack;
                    var distance = (offset - trail * Mathf.Clamp01(Vector3.Dot(offset, trail) / length2)).sqrMagnitude;
                    if (distance > 30f * 30f)
                        continue;
                    var spot = lamp.type == LightType.Spot;
                    if (spot ? lamp.transform.forward.y > -0.8f : lamp.type != LightType.Point)
                        continue;
                    var range = Mathf.Max(spot ? 14f : 0.1f, lamp.range);
                    var score = (1f - distance / (range * range)) * Mathf.Min(1f, lamp.intensity * (spot ? 0.3f : 1f));
                    if (lamp == firstLamp.Target || lamp == secondLamp.Target)
                        score *= 1.2f;
                    if (score > high)
                    {
                        next = best;
                        low = high;
                        best = lamp;
                        high = score;
                    }
                    else if (score > low)
                    {
                        next = lamp;
                        low = score;
                    }
                }
            }
            // Keep the slots stable as the order changes.
            if (best == secondLamp.Target || next != null && next == firstLamp.Target)
                (best, next) = (next, best);
            firstLamp.Target = best;
            secondLamp.Target = next;
        }

        private struct Lamp
        {
            public Light Source, Target;
            public float Fade;
            public Vector3 Offset;
        }

        private void UpdateLamp(int slot, ref Lamp lamp)
        {
            // Fade out a displaced lamp before reusing its slot. A downward
            // spotlight lights the smoke by reflection from its pool on the
            // ground. An offset from the lamp survives floating origin shifts.
            if (lamp.Source != lamp.Target && (lamp.Source == null || lamp.Fade <= 0f))
            {
                lamp.Source = lamp.Target;
                lamp.Offset = Vector3.zero;
                lamp.Fade = 0f;
                if (lamp.Source != null && lamp.Source.type == LightType.Spot)
                {
                    var t = lamp.Source.transform;
                    if (Physics.Raycast(t.position, t.forward, out var hit, lamp.Source.range,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        lamp.Offset = hit.point - t.position;
                }
            }
            lamp.Fade = Mathf.MoveTowards(lamp.Fade, lamp.Source == lamp.Target ? 1f : 0f, Time.deltaTime * 6f);
            var spot = lamp.Source != null && lamp.Source.type == LightType.Spot;
            var gain = !spot ? 0.25f : lamp.Offset != Vector3.zero ? 0.075f : 0f;
            Sample(slot, lamp.Source, lamp.Offset, spot ? 14f : 0f, gain, lamp.Fade);
        }

        private void Sample(int slot, Light source, Vector3 offset, float minRange, float gain, float fade = 1f)
        {
            if (source == null || gain <= 0f || !source.isActiveAndEnabled || source.intensity <= 0f)
            {
                LocalLightColors[slot] = Vector4.zero;
                return;
            }
            var p = source.transform.position + offset;
            var range = Mathf.Clamp(source.range, Mathf.Max(0.1f, minRange), 30f);
            LocalLightPlaces[slot] = new Vector4(p.x, p.y, p.z, 1f / (range * range));
            var color = QualitySettings.activeColorSpace == ColorSpace.Linear ? source.color.linear : source.color;
            LocalLightColors[slot] = color * (Mathf.Min(0.8f, source.intensity * gain) * fade);
        }
    }
}
