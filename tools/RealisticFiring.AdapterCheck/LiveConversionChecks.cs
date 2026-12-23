using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RealisticFiring.Sim;
using RealisticFiring.Upgrades;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The stock engines' conversion built where it stands (StockLiveConversion): the
    /// game's members it rebuilds the engine with are there, and the stock
    /// save keys it relies on are the game's.
    /// </summary>
    internal static class LiveConversionChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            var game = typeof(StockLiveConversion).GetNestedType("Game", BindingFlags.NonPublic);
            var unbound = game != null ? GameMembers.Unbound(new[] { game }) : null;
            check(game != null && unbound.Count == 0,
                "the live conversion finds the car pool switch, the deleted unique cars, the car's destroyed event, the game's car loading and connection restoring, and the last loco's setter"
                + (unbound != null && unbound.Count > 0 ? $" ({string.Join("; ", unbound.Values)})" : ""));

            var instantiate = typeof(CarsSaveManager).GetMethod("InstantiateCarFromSavegame", BindingFlags.NonPublic | BindingFlags.Static);
            var parameters = instantiate?.GetParameters().Select(p => p.ParameterType).ToArray();
            check(instantiate != null && instantiate.ReturnType == typeof(TrainCar) && parameters.Length == 2
                  && parameters[0] == typeof(Newtonsoft.Json.Linq.JObject) && parameters[1].Name == "RailTrack[]",
                "the game still builds a saved car from its JObject and the ordered tracks, as the live conversion calls it");

            // The keys GetCarSaveData writes that the live conversion reads or edits.
            var keys = typeof(CarsSaveManager).GetFields(BindingFlags.NonPublic | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()).ToList();
            check(new[] { "carGuid", "id", "unique", "bog1TrackChildInd", "bog2TrackChildInd", "couplerStateF", "couplerStateR", "simCarState" }.All(keys.Contains),
                "the game's car save still keys its GUID, ID, unique flag, bogies' tracks, couplers, and sim state as the live conversion reads them");

            // The S060 carries its own fuel in the saved sim. Clear the fire only.
            var saved = JObject.Parse(@"{'carGuid':'s060', 'couplerStateF':{'coupled':true}, 'simCarState':
                {'sim':{'coalContainer':{'amount':321.25}, 'firebox':{'fireOn':true, 'coalMass':0.1, 'rfBrick':800,
                'rfOilTemp':70, 'rfVapor':0.3, 'rfOwnedEngineFee':7, 'coalEnvDmg':11}, 'boiler':{'pressure':8}}}}");
            var expected = (JObject)saved.DeepClone();
            var cold = new JObject { [RealisticFirebox.CoalMassSaveKey] = 0f, [OwnedEngineDebt.SaveKey] = 7,
                [RealisticFirebox.CoalEnvDamageSaveKey] = 11 };
            expected["simCarState"]["sim"]["firebox"] = cold;
            var oil = (JObject)saved["simCarState"]["sim"]["firebox"];
            check(RealisticOilFirebox.IsOilSave(oil) && !RealisticOilFirebox.IsOilSave(cold)
                  && JToken.DeepEquals(RealisticOilFirebox.ReturnToCoal(oil), cold),
                "reloading a pending return to coal discards pooled oil and vapor while retaining fees");
            StockLiveConversion.PutFireOut("firebox", saved);
            check(JToken.DeepEquals(expected, saved), "returning an S060 to coal clears only the fire, preserving bunker, boiler, debts, GUID and coupler state");

            // An engine deleted that could not be spawned again goes into the save, once (#434).
            var cars = JObject.Parse("{'trackHash':'h', 'carsData':[{'carGuid':'a'}, {'carGuid':'b'}]}");
            HeldEngines.WithHeld(cars, new[] { JObject.Parse("{'carGuid':'b', 'id':'old'}"), JObject.Parse("{'carGuid':'lost', 'id':'L-022'}") });
            check(string.Join(",", cars["carsData"].Select(c => (string)c["carGuid"])) == "a,b,lost" && cars["carsData"][1]["id"] == null
                  && keys.Contains("carsData"),
                "an engine a failed rebuild lost is saved with the cars, and one that stands there is saved as it stands");

            var fees = HeldEngines.WithFees(new[] { JObject.Parse("{'id':'L-001', 't':1.0}") }, new[] { ("L-001", new DateTime(1999, 1, 1)), ("L-022", new DateTime(2000, 1, 1)) });
            check(fees.Length == 2 && (double)fees[0]["t"] == 1.0 && (string)fees[1]["id"] == "L-022" && DateTime.FromOADate((double)fees[1]["t"]) == new DateTime(2000, 1, 1),
                "a lost engine's fees keep the date they run from, in the game's own list");
            var let = JObject.Parse("{'couplerStateF':8, 'airHoseF':true, 'airCockF':true, 'couplerStateR':8}");
            HeldEngines.Uncouple(let, "F");
            check((int)let["couplerStateF"] == (int)ChainCouplerInteraction.State.Parked && !(bool)let["airHoseF"] && !(bool)let["airCockF"] && (int)let["couplerStateR"] == 8,
                "a coupling to a car that has gone is let go in the save, and the other end's kept");
            var stood = new HeldEngines.Engine { Guid = "lost", Id = "L-022", Data = JObject.Parse("{'couplerStateF':8, 'position':{'x':1.0}}") };
            var once = stood.ForOneSave();
            HeldEngines.Uncouple(once.Data, "F");
            once.Data["position"]["x"] = 2.0;
            check(once.Guid == "lost" && (int)stood.Data["couplerStateF"] == 8 && (double)stood.Data["position"]["x"] == 1.0 && (int)stood.ForOneSave().Data["couplerStateF"] == 8,
                "a save that lets a lost engine's coupling go or moves it leaves the next save the engine as it stood");
            var alive = HarmonyLib.AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr");
            var cleared = (TrainCar)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TrainCar));
            var itsEnd = (Coupler)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Coupler));
            alive.SetValue(cleared, new IntPtr(1));
            alive.SetValue(itsEnd, new IntPtr(1));
            itsEnd.train = cleared;
            check(!HeldEngines.StillThere(new HeldEngines.End { Other = itsEnd }), "a car the game has cleared away and keeps for its next spawn is not taken for standing at a lost engine");
            var beside = JObject.Parse("{'carsData':[{'carGuid':'a'}, {'carGuid':'tender', 'couplerStateF':0, 'airHoseF':false, 'airCockF':false, 'couplerStateR':8}]}");
            HeldEngines.Recouple(beside, "tender", "F", 7, true, true);
            HeldEngines.Recouple(beside, "gone", "F", 7, true, true);
            var tender = beside["carsData"][1];
            check((int)tender["couplerStateF"] == 7 && (bool)tender["airHoseF"] && (bool)tender["airCockF"] && (int)tender["couplerStateR"] == 8 && beside["carsData"][0]["couplerStateF"] == null,
                "a car still standing at a lost engine has its end of the coupling saved as it was, chain, hose and cock");
            check(HeldEngines.PatchesIn(new[] { typeof(Patches.CabRopePatch).FullName })
                  && typeof(HeldEngines).GetNestedTypes(BindingFlags.NonPublic).Where(t => t.IsDefined(typeof(HarmonyLib.HarmonyPatch), false)).All(t => !HeldEngines.PatchesIn(new[] { t.FullName })),
                "with a patch out that saves a lost engine, none is rebuilt where it stands");

            var pooling = typeof(CarSpawner).GetField("useCarPooling", BindingFlags.NonPublic | BindingFlags.Instance);
            check(pooling != null && pooling.FieldType == typeof(bool),
                "the car spawner's pooling switch, turned off while the old engine is deleted so it is never reused, is there");
        }
    }
}
