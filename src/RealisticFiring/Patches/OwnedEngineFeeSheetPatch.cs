using DV.Booklets;
using DV.ServicePenalty;
using HarmonyLib;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// An owned engine's environmental fee (<see cref="OwnedEngineDebt"/>)
    /// prints as an ordinary engine's fee for the same damage: its
    /// environmental damage summed and on the sheet's environment page. The
    /// game prints every "other" fee as a job's leftovers, which showed this
    /// one as "Well done!", "No environment damage", and its damage under a
    /// placeholder name. Every other fee prints as before.
    /// </summary>
    [HarmonyPatch(typeof(BookletCreator_Debt), nameof(BookletCreator_Debt.Create),
        new[] { typeof(DisplayableDebt), typeof(Vector3), typeof(Quaternion), typeof(Transform) })]
    internal static class OwnedEngineFeeSheetPatch
    {
        private static bool Prefix(DisplayableDebt debt, Vector3 position, Quaternion rotation, Transform parent, ref FeesReport __result)
        {
            if (!(debt is OwnedEngineDebt owned))
                return true;
            Debt_data sheet;
            try
            {
                sheet = owned.SheetData();
            }
            catch (System.Exception e)
            {
                Faults.Report("printing an owned engine's fee sheet", null, e);
                return true;
            }
            if (sheet == null)
                return true;
            __result = BookletCreator_Debt.Create(sheet, position, rotation, parent);
            return false;
        }
    }
}
