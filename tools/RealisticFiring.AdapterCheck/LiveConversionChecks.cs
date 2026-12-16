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

            var pooling = typeof(CarSpawner).GetField("useCarPooling", BindingFlags.NonPublic | BindingFlags.Instance);
            check(pooling != null && pooling.FieldType == typeof(bool),
                "the car spawner's pooling switch, turned off while the old engine is deleted so it is never reused, is there");
        }
    }
}
