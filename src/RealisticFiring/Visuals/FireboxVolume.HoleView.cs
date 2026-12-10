using System.Collections.Generic;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    internal sealed partial class FireboxVolume
    {
        // Volumes with a fitted hole, for the cameras' hook.
        private static readonly List<FireboxVolume> Holed = new List<FireboxVolume>();
        private static bool holeHooked;

        // The fitted hole's rows: the box's centered cube to the hole's
        // across and up (0 to 1 over it) and to how far past its plane, m.
        private Vector4 holeAcross;
        private Vector4 holeUp;
        private Vector4 holePlane;
        private bool limitOff;

        /// <summary>Whether the last camera drawn stood at the door, its firehole limit dropped (#165).</summary>
        internal bool AtDoor => limitOff;

        private void FitHole(Vector4 across, Vector4 up, Vector4 plane)
        {
            holeAcross = across;
            holeUp = up;
            holePlane = plane;
            material.SetVector(HoleAcrossId, across);
            material.SetVector(HoleUpId, up);
            material.SetVector(HolePlaneId, plane);
            if (!Holed.Contains(this))
                Holed.Add(this);
            if (!holeHooked)
            {
                Camera.onPreCull += AtEachCamera;
                holeHooked = true;
            }
        }

        private void ForgetHole()
        {
            Holed.Remove(this);
            if (Holed.Count == 0 && holeHooked)
            {
                Camera.onPreCull -= AtEachCamera;
                holeHooked = false;
            }
        }

        // Each camera, before it draws: a camera at the door, whose near plane
        // cuts the backhead and the door away, sees the fire by the scene's
        // depth alone; any other keeps the firehole limit (FireholeView).
        private static void AtEachCamera(Camera camera)
        {
            if (camera == null)
                return;
            for (var i = Holed.Count - 1; i >= 0; i--)
            {
                var volume = Holed[i];
                if (volume == null)
                {
                    Holed.RemoveAt(i);
                    continue;
                }
                if (volume.box == null || volume.material == null || volume.boxRenderer == null || !volume.boxRenderer.enabled)
                    continue;
                var eye = volume.box.InverseTransformPoint(camera.transform.position);
                var at = new Vector4(eye.x, eye.y, eye.z, 1f);
                var behind = Vector4.Dot(volume.holePlane, at);
                volume.limitOff = FireholeView.AtDoor(Vector4.Dot(volume.holeAcross, at), Vector4.Dot(volume.holeUp, at),
                    behind, camera.nearClipPlane);
                volume.material.SetVector(HolePlaneId, volume.limitOff ? Vector4.zero : volume.holePlane);

                // When outside the firehole in the cab, draw a 2-triangle portal quad
                // with ZTest LEqual so hardware Early-Z rejects closed door and backhead pixels.
                var usePortal = UsePortal > 0.5f && volume.portalMesh != null && volume.boxFilter != null
                                && !volume.limitOff && behind < -(camera.nearClipPlane + 0.08f);
                volume.usingPortal = usePortal;
                if (volume.boxFilter != null)
                {
                    var targetMesh = usePortal ? volume.portalMesh : UnitCube();
                    if (volume.boxFilter.sharedMesh != targetMesh)
                        volume.boxFilter.sharedMesh = targetMesh;
                }
                volume.material.SetFloat(CullModeId, usePortal ? 0f : 1f);
                volume.material.SetFloat(ZTestModeId, usePortal ? 4f : 8f);
            }
        }
    }
}
