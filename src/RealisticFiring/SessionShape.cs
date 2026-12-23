using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Sim;

namespace RealisticFiring
{
    /// <summary>
    /// The settings that shape a loco's sim, controls, and fittings, as this
    /// session was built with them (a change waits for a restart), and the
    /// cylinders and shovelful, which each player works out for themselves:
    /// every player's must match the host's. The DvMp add-on sets each as a
    /// join setting. (The Multiplayer add-on's hello carries only the wire
    /// formats since 1.30: there a guest takes the host's gameplay settings
    /// for the session, <see cref="Core.HostGameplaySettings"/>.)
    /// </summary>
    internal static class SessionShape
    {
        /// <summary>Each setting's name and value; a null value for a name that is whole on its own.</summary>
        internal static IEnumerable<KeyValuePair<string, string>> Parts()
        {
            var settings = Main.Settings;
            var session = Main.Session;
            yield return Part("mirror layout", ClientMirror.LayoutSignature);
            yield return Part(SessionHudPolicy.Protocol, null);
            yield return Part("realistic fireboxes", $"{session.RealisticFireboxes}");
            yield return Part("realistic injectors", $"{session.RealisticInjectors}");
            yield return Part("injector steam valves", $"{session.InjectorSteamValves}");
            yield return Part("fusible plugs", $"{session.FusiblePlugs}");
            yield return Part("S282 stoker", $"{session.RetrofitS282Stoker}");
            yield return Part("stoker jams", $"{session.StokerJams}");
            yield return Part("S282 feed pump", $"{session.S282FeedPump}");
            yield return Part("S282 booster", $"{session.S282Booster}");
            yield return Part("S282 oil burner", $"{session.S282OilBurner}");
            yield return Part("S060 oil burner", $"{session.S060OilBurner}");
            yield return Part("boosters", $"{session.FitBoosters}");
            yield return Part("feed pumps", $"{session.FitFeedPumps}");
            yield return Part("oil burners", $"{session.RealisticOilBurners}");
            yield return Part("unlisted engines", $"{session.UnlistedEngines}");
            // Which shed stands give hot water and the plant's steam (1.31): every player's stands must be the same.
            yield return Part("hot water at every stand", $"{session.HotWaterStands}");
            yield return Part("maker fits", MakerFitRegistry.SessionFingerprint());
            // A part this game runs stock for a failed patch: the others would run the mod's (#450).
            yield return Part("parts left stock", LeftStock);
            // Gameplay settings the loco's own game reads as it runs the sim: under DvMp that is the
            // game of whoever drives it, so every player's must be the host's (Astra's package
            // review, 2026-12-06: these changed with the driver).
            yield return Part("rain wets coal", $"{settings.RainWetsCoal}");
            yield return Part("clinker tendency", settings.ClinkerTendency.ToString("F1", CultureInfo.InvariantCulture));
            yield return Part("injector priming and heat", $"{settings.InjectorTechniqueAndHeat}");
            yield return Part("water impurities", $"{settings.BoilerWaterImpurities}");
            yield return Part("feed water quality", $"{settings.BoilerWaterQuality}");
            yield return Part("water pace", settings.BoilerWaterPace.ToString("F2", CultureInfo.InvariantCulture));
            yield return Part("boiler thermal shock", $"{settings.BoilerThermalShock}");
            yield return Part("superheater care", $"{settings.SuperheaterCare}");
            yield return Part("realistic cylinders", $"{settings.RealisticCylinders && Patches.CorePatches.Cylinders}");
            yield return Part("cylinder wear", $"{settings.CylinderWear}");
            yield return Part("caboose stove", $"{settings.CabooseStove}");
            // Whether the prototype's automatic fire doors are fitted at all, as the Multiplayer add-on shares it (1.30).
            yield return Part("automatic fire doors", $"{Main.EffectivePrototypeAutoFireDoor}");
            // The accelerated startup's bigger shovelfuls: each player scoops their own, so all must agree.
            yield return Part("startup shovelfuls", $"{settings.StartupShovelBoost}");
            // The largest only: each player's mouse wheel picks their own below it.
            yield return Part("shovelful", $"{settings.Shovelful.ToString("F1", CultureInfo.InvariantCulture)} kg");
        }

        /// <summary>All of them in one line.</summary>
        internal static string Text() =>
            string.Join(";", Parts().Select(p => p.Value == null ? p.Key : $"{p.Key} {p.Value}"));

        /// <summary>The parts of the simulation this game runs stock because a patch of theirs failed, and the patches that did, or "none".</summary>
        internal static string LeftStock => Patches.CorePatches.Compared;

        private static KeyValuePair<string, string> Part(string name, string value) => new KeyValuePair<string, string>(name, value);
    }
}
