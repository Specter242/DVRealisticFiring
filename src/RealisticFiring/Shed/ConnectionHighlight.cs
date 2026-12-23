using System.Collections.Generic;
using DV.Highlighting;
using DV.Utils;
using UnityEngine;
using VerletRope;

namespace RealisticFiring.Shed
{
    /// <summary>
    /// While the player carries a shed hose's coupling, the engines' free
    /// connections it fits and reaches, outlined as the game outlines what
    /// the player points at, through the engine too: where a hose goes is the
    /// players' most asked question, and the words
    /// (<see cref="ShedConnections.WhereItGoes"/>) are gone in seconds. One
    /// for each stand's hose, worked by its <see cref="StandPlugWatch"/>.
    /// </summary>
    internal sealed class ConnectionHighlight
    {
        // Looked at again this often, in s: an engine moves in or out of
        // reach, or another hose takes its connection. Drawn again each time,
        // as the game's photo mode clears what is outlined.
        private const float LookEvery = 0.25f;

        private readonly PropHose hose;
        private readonly RopeBehaviour rope;
        private readonly HoseKind kind;
        private List<HighlightTag> lit = new List<HighlightTag>();
        private List<HighlightTag> reached = new List<HighlightTag>();
        private float lookAt;
        private bool carrying, wanted;

        public ConnectionHighlight(PropHose hose)
        {
            this.hose = hose;
            rope = hose.GetComponent<RopeBehaviour>();
            kind = HoseKind.ByTag(hose.plug.connectionTag);
        }

        /// <summary>Every frame: <paramref name="carried"/>, the player has the coupling in hand and in nothing.</summary>
        public void Tick(bool carried)
        {
            if (!carried)
            {
                if (carrying)
                    Clear();
                return;
            }
            if (!carrying)
            {
                carrying = true;
                lookAt = 0f;
                // A player who has the game outline no controls gets none of this.
                wanted = kind != null && rope != null && GamePreferences.Get<bool>(Preferences.HighlightControls);
            }
            if (!wanted || Time.unscaledTime < lookAt)
                return;
            lookAt = Time.unscaledTime + LookEvery;
            // As far as the game lets the coupling be pulled before it comes out of the hand.
            ShedConnections.InReach(kind, hose.hoseStationOrigin.position, rope.ropeParams.ropeLength * hose.maxLengthMultiplier, reached);
            foreach (var tag in lit)
                if (!reached.Contains(tag))
                    Show(tag, false);
            foreach (var tag in reached)
                Show(tag, true);
            (lit, reached) = (reached, lit);
        }

        /// <summary>Nothing outlined any more.</summary>
        public void Clear()
        {
            carrying = false;
            foreach (var tag in lit)
                Show(tag, false);
            lit.Clear();
        }

        // Of the generic kind: the game clears its controls' and items'
        // outlines each time the player looks away from one. Without the
        // "obstructed" material, as the game's own call for items near by:
        // with it, whatever stands in front hides the outline, and the S060's
        // connections are hidden by its tanks and wheels.
        private static void Show(HighlightTag tag, bool on)
        {
            var highlighter = tag != null ? SingletonBehaviour<AGeneralHighlighter>.Instance : null;
            if (highlighter != null)
                highlighter.ToggleHighlight(on, tag, AGeneralHighlighter.HighlightType.Generic, useObstructedMaterial: false, forced: !on);
        }
    }
}
