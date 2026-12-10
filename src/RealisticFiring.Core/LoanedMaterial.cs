using System;

namespace RealisticFiring.Core
{
 public static class LoanedMaterial
    {
        public const string SnowSuffix = " [DVSeasons native snow]";
        private const string SnowShader = "SnowVehicleStandard";

        /// <summary>The shader the lender's variants are made from; the copy's own material goes back to it.</summary>
        public const string OriginalShader = "Standard";

        /// <summary>Whether a material of this name and shader is lent by another mod and not the copy's to keep.</summary>
        public static bool IsLoaned(string materialName, string shaderName)
        {
            if (materialName != null && materialName.EndsWith(SnowSuffix, StringComparison.Ordinal))
                return true;
            return shaderName != null && shaderName.IndexOf(SnowShader, StringComparison.Ordinal) >= 0;
        }

        /// <summary>The original material's name, the lender's suffix taken off.</summary>
        public static string OriginalName(string materialName)
        {
            if (materialName == null)
                return null;
            return materialName.EndsWith(SnowSuffix, StringComparison.Ordinal)
                ? materialName.Substring(0, materialName.Length - SnowSuffix.Length)
                : materialName;
        }
    }
}
