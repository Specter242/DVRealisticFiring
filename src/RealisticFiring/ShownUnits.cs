using RealisticFiring.Core;

namespace RealisticFiring
{
 internal static class ShownUnits
    {
#if PUBLIC_RELEASE
        internal static DisplayUnits Readout => default;
        internal static DisplayUnits Lengths => default;

        /// <summary>What a cached card is keyed on: never changes here.</summary>
        internal static (bool Pressure, bool Distance) DisplayKey => (false, false);

        internal static void Start()
        {
        }
#else
        internal static DisplayUnits Readout => ImperialLink.Readout;
        internal static DisplayUnits Lengths => ImperialLink.Lengths;
        internal static (bool Pressure, bool Distance) DisplayKey => ImperialLink.DisplayKey;
        internal static void Start() => ImperialLink.Start();
#endif
    }
}
