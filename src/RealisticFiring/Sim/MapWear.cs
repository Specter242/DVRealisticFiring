using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// The pace of the rings' and valves' wear on the map loaded (<see cref="CylinderBlow.MapPace"/>, #217): 1 on the
    /// stock map, slower on a larger one such as Murphy Branch, read from the game's world size.
    /// </summary>
    internal static class MapWear
    {
        private static LevelInfo seen;
        private static float pace = 1f;

        internal static float Pace
        {
            get
            {
                var level = LevelInfo.Instance;
                if (level == null)
                    return 1f;
                if (level != seen)
                {
                    seen = level;
                    var size = LevelInfo.WorldSize;
                    var span = Mathf.Max(size.x, size.z);
                    pace = CylinderBlow.MapPace(span);
                    Main.Mod.Logger.Log($"the map is {span / 1000f:F1} km across: valve and cylinder wear at {pace:P0} of the stock map's");
                }
                return pace;
            }
        }
    }
}
