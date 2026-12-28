using System.Collections.Generic;
using System.IO;
using DvMp.Api;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticFiring.Upgrades;

namespace RealisticFiring.DvMp
{
    /// <summary>
    /// The host's rules for everyone: whether the mod's displays are hidden
    /// and whether a lighter lights laid coal (<see cref="Wire.Rules"/>), and
    /// the engines' fittings (<see cref="Wire.Fittings"/>), both kept as DvMp's
    /// world state, which a guest has whole as its session starts. And the
    /// settings that shape a loco (<see cref="SessionShape"/>), each a DvMp
    /// join setting: a player whose differ from the host's cannot join, and
    /// is told which.
    /// </summary>
    internal static class SessionRules
    {
        private static (bool Hidden, bool LighterLightsCoal)? rulesSet;
        private static long fittingsKeySet = -1;
        private static byte[] fittingsSet, builtSet;

        // The host lists its engines again this often, in s: one spawned or refitted leaves the fittings' key as it was.
        // A guest reads the list again as often, for engines it names that aren't built here yet and for a copy
        // built again since (a rerail or respawn), whose fittings are kept by the copy (#236).
        private const float FittingsEvery = 1f;
        private static float fittingsDue;
        private static (int Listed, int Here, bool PerLoco) lastHeard = (-1, -1, false);

        // The shape is set again this often, in s, for a setting changed in the menu.
        private const float ShapeEvery = 2f;
        private static float shapeDue;
        private static readonly Dictionary<string, string> shapeSet = new Dictionary<string, string>();

        internal static void Register()
        {
            DvMpApi.WorldStateChanged += key => Integration.Guard("the host's rules", () => Heard(key));
        }

        internal static void Started()
        {
            rulesSet = null;
            fittingsKeySet = -1;
            fittingsSet = builtSet = null;
            fittingsDue = 0f;
            lastHeard = (-1, -1, false);
            HudPolicy.Reset();
            LighterRule.Reset();
            if (DvMpApi.IsGuest)
            {
                // Its join state is all here: the host's rules, or none from a host that never set them.
                if (!HeardRules())
                    HudPolicy.Receive(false);
                HeardBuilt();
                HeardFittings();
            }
        }

        internal static void Ended()
        {
            HudPolicy.Reset();
            LighterRule.Reset();
            Fittings.ClearHostOverrides();
        }

        internal static void Tick(float now)
        {
            if (now >= shapeDue)
            {
                shapeDue = now + ShapeEvery;
                SetShape();
            }
            if (DvMpApi.IsGuest && now >= fittingsDue)
            {
                fittingsDue = now + FittingsEvery;
                HeardFittings(again: true);
            }
            if (!DvMpApi.IsHost)
                return;
            var rules = (Main.Settings.HostHidesHud, Main.Settings.LighterLightsCoal);
            if (rulesSet != rules && DvMpApi.SetWorldState(Wire.Rules, Wire.RulesState(rules.HostHidesHud, rules.LighterLightsCoal)))
                rulesSet = rules;
            // As the Multiplayer add-on: worked out again when the flags or the fittings' version change.
            var key = FittingsKey();
            if (fittingsKeySet != key || now >= fittingsDue)
            {
                fittingsDue = now + FittingsEvery;
                var state = FittingsState(out var built);
                if (builtSet == null || !Same(built, builtSet))
                {
                    if (!DvMpApi.SetWorldState(Wire.Locomotives, built))
                        return;
                    builtSet = built;
                }
                if (fittingsSet == null || !Same(state, fittingsSet))
                {
                    if (!DvMpApi.SetWorldState(Wire.Fittings, state))
                        return;
                    fittingsSet = state;
                }
                fittingsKeySet = key;
            }
        }

        /// <summary>Each part of the session's shape as a join setting; set at load and as a setting changes.</summary>
        internal static void SetShape()
        {
            foreach (var part in SessionShape.Parts())
            {
                var key = Wire.ShapePrefix + part.Key;
                var value = part.Value ?? "yes";
                if (key.Length > DvMpApi.MaxKey)
                    key = key.Substring(0, DvMpApi.MaxKey);
                if (value.Length > DvMpApi.MaxJoinSettingValue)
                    value = value.Substring(0, DvMpApi.MaxJoinSettingValue);
                if (shapeSet.TryGetValue(key, out var was) && was == value)
                    continue;
                DvMpApi.SetJoinSetting(key, value);
                shapeSet[key] = value;
            }
        }

        private static void Heard(string key)
        {
            if (!DvMpApi.IsGuest)
                return;
            if (key == Wire.Rules)
                HeardRules();
            else if (key == Wire.Locomotives)
                HeardBuilt();
            else if (key == Wire.Fittings)
                HeardFittings();
        }

        private static bool HeardRules()
        {
            if (!DvMpApi.TryGetWorldState(Wire.Rules, out var state) || !Wire.ReadRules(state, out var hidden, out var lights))
                return false;
            HudPolicy.Receive(hidden);
            LighterRule.Receive(lights);
            return true;
        }

        // ---- Fittings: fleet-wide flags, and per locomotive each engine's mask by its DvMp ID ----

        private static readonly UpgradeId[] Flags =
        {
            UpgradeId.BrickArch, UpgradeId.OverFireJets, UpgradeId.S282Stoker, UpgradeId.S282FeedPump, UpgradeId.S282Booster,
            UpgradeId.SniftingValves, UpgradeId.DriftingValve, UpgradeId.ByPassValves, UpgradeId.AutomaticFireDoor, UpgradeId.S282OilBurner,
        };

        private static bool FleetFlag(UpgradeId id)
        {
            switch (id)
            {
                case UpgradeId.BrickArch: return Fittings.Arch;
                case UpgradeId.OverFireJets: return Fittings.Jets;
                case UpgradeId.S282Stoker: return Fittings.Stoker;
                case UpgradeId.S282FeedPump: return Fittings.FeedPump;
                case UpgradeId.S282Booster: return Fittings.Booster;
                case UpgradeId.SniftingValves: return Fittings.Snifting;
                case UpgradeId.DriftingValve: return Fittings.DriftingValve;
                case UpgradeId.ByPassValves: return Fittings.ByPass;
                case UpgradeId.AutomaticFireDoor: return Fittings.AutoFireDoor;
                case UpgradeId.S282OilBurner: return Fittings.OilBurner;
                default: return false;
            }
        }

        private static long FittingsKey()
        {
            long key = (uint)Fittings.Version;
            for (var i = 0; i < Flags.Length; i++)
            {
                if (FleetFlag(Flags[i]))
                    key |= 1L << (32 + i);
            }
            if (Fittings.IsPerLocomotive)
                key |= 1L << 63;
            return key;
        }

        // DvMp calls SpawnLoadedCar with the host GUID. The firebox is built then,
        // before a net ID can resolve the engine. Preserve the running graph even
        // during the interval between buying a conversion and reloading the world.
        private static void HeardBuilt()
        {
            if (DvMpApi.TryGetWorldState(Wire.Locomotives, out var state) && Wire.ReadBuilt(state, out var engines))
                Fittings.SetHostLocomotives(engines);
        }

        private static byte[] FittingsState(out byte[] built)
        {
            var perLoco = Fittings.IsPerLocomotive;
            var cars = new List<(uint, ushort)>();
            var engines = new List<HostLocomotive>();
            var named = new HashSet<System.Guid>();
            // Each engine's mask in either scope: fleet-wide, a guest takes from it only what the flags don't carry
            // (Fittings.FromHostPerLocomotiveOnly, the S282's two-person cab); a guest before 1.31.3-dvmp.14 reads
            // the list only per locomotive.
            foreach (var car in ClientMirror.Cars())
            {
                if (car == null || car.carLivery == null || !UpgradeKeys.IsEligibleLivery(car.carLivery.id))
                    continue;
                var mask = Fittings.EffectiveMask(car);
                if (DvMpApi.TryGetNetId(car, out var id))
                    cars.Add((id, (ushort)mask));
                if (HostLocomotive.TryParseGuid(Fittings.CarGuidOf(car), out var guid) && named.Add(guid))
                    engines.Add(new HostLocomotive(guid, mask, StockOilConversion.TryBuilt(car, out var oil) ? oil : (bool?)null));
            }
            if (perLoco)
                foreach (var (text, mask) in Fittings.BoughtLocomotives())
                    if (HostLocomotive.TryParseGuid(text, out var guid) && named.Add(guid))
                        engines.Add(new HostLocomotive(guid, mask));
            built = Wire.BuiltState(engines);
            return Wire.Write(w =>
            {
                foreach (var flag in Flags)
                    w.Write(FleetFlag(flag));
                w.Write(perLoco);
                w.Write((ushort)Fittings.Version);
                w.Write(cars.Count);
                foreach (var (id, mask) in cars)
                {
                    w.Write(id);
                    w.Write(mask);
                }
            });
        }

        private static void HeardFittings(bool again = false)
        {
            if (!DvMpApi.TryGetWorldState(Wire.Fittings, out var state))
                return;
            var flags = new bool[Flags.Length];
            var perLoco = false;
            ushort version = 0;
            var cars = new List<(uint, ushort)>();
            if (!Wire.Read(state, r =>
                {
                    for (var i = 0; i < flags.Length; i++)
                        flags[i] = r.ReadBoolean();
                    perLoco = r.ReadBoolean();
                    version = r.ReadUInt16();
                    var count = r.ReadInt32();
                    if (count < 0 || count > state.Length / 6)
                        return false;
                    for (var i = 0; i < count; i++)
                        cars.Add((r.ReadUInt32(), r.ReadUInt16()));
                    return true;
                }))
            {
                Integration.Warn("The host's fittings did not read; this game keeps its own");
                return;
            }
            for (var i = 0; i < Flags.Length; i++)
                Fittings.SetHostOverride(Flags[i], flags[i]);
            // Fleet-wide, the flags omit the two-person cab, second air pump and speedometer (an older guest reads the
            // flags by their exact length), but every engine the host lists has the fleet's: taken from them, an
            // engine missing from the list, or a copy built again since, has the host's word too (#236).
            var fleetOnly = default(UpgradeMask?);
            if (!perLoco && cars.Count > 0)
            {
                var common = Fittings.FromHostPerLocomotiveOnly;
                foreach (var (_, mask) in cars)
                    common &= (UpgradeMask)mask;
                fleetOnly = common;
            }
            Fittings.SetHostOverride(UpgradeId.S282TwoPersonCab, fleetOnly.HasValue ? (fleetOnly.Value & UpgradeMask.S282TwoPersonCab) != 0 : (bool?)null);
            Fittings.SetHostOverride(UpgradeId.S282SecondAirPump, fleetOnly.HasValue ? (fleetOnly.Value & UpgradeMask.S282SecondAirPump) != 0 : (bool?)null);
            Fittings.SetHostOverride(UpgradeId.S060OilBurner, fleetOnly.HasValue ? (fleetOnly.Value & UpgradeMask.S060OilBurner) != 0 : (bool?)null);
            Fittings.SetHostOverride(UpgradeId.Speedometer, fleetOnly.HasValue ? (fleetOnly.Value & UpgradeMask.Speedometer) != 0 : (bool?)null);
            Fittings.HostPerLocomotive = perLoco;
            // In either scope: fleet-wide, Fittings takes from these only what the flags don't carry.
            var resolved = new List<(TrainCar, UpgradeMask)>();
            foreach (var (id, mask) in cars)
            {
                if (DvMpApi.TryGetCar(id, out var car) && car != null)
                    resolved.Add((car, (UpgradeMask)mask));
            }
            // For a guest's log: what the host listed and what of it is here, as it changes (#215, gauges coming and going).
            var heard = (cars.Count, resolved.Count, perLoco);
            if (heard != lastHeard)
            {
                lastHeard = heard;
                Integration.Log($"the host's fittings: {(perLoco ? "per locomotive" : "fleet-wide")}, {cars.Count} engines listed, {resolved.Count} of them here, host version {version}" + (again ? " (asked again)" : ""));
            }
            if (cars.Count > 0 || perLoco)
                Fittings.ApplyHostPerCar(resolved, version, replaceAll: true);
            else
                Fittings.ClearHostPerCar();
            // Asked again for engines not built yet, only a change to them (ApplyHostPerCar's own) refits anything.
            if (!again)
                Fittings.Changed();
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (var i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }
    }
}
