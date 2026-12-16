using System;
using System.Collections.Generic;
using System.Globalization;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Sim-shaping session flags that govern how locomotives are built on spawn.
    /// In multiplayer, a guest inherits the host's flags for the session before
    /// trainsets spawn rather than being kicked for mismatched settings.
    /// </summary>
    [Flags]
    public enum SessionFlags : ushort
    {
        None = 0,
        RealisticFireboxes = 1 << 0,
        RealisticInjectors = 1 << 1,
        InjectorSteamValves = 1 << 2,
        FusiblePlugs = 1 << 3,
        RetrofitS282Stoker = 1 << 4,
        StokerJams = 1 << 5,
        S282FeedPump = 1 << 6,
        S282Booster = 1 << 7,
        S282OilBurner = 1 << 8,
        FitBoosters = 1 << 9,
        FitFeedPumps = 1 << 10,
        RealisticOilBurners = 1 << 11,
        UnlistedEngines = 1 << 12,
        HotWaterStands = 1 << 13,
        S060OilBurner = 1 << 14,
        AllMask = (1 << 15) - 1,
    }

    /// <summary>Live gameplay toggles shared from the host to guests for the session.</summary>
    [Flags]
    public enum LiveSettingsFlags : byte
    {
        None = 0,
        RealisticCylinders = 1 << 0,
        CabooseStove = 1 << 1,
        StartupShovelBoost = 1 << 2,
        PrototypeAutoFireDoor = 1 << 3,
        AllMask = (1 << 4) - 1,
    }

    /// <summary>
    /// The host's authoritative gameplay settings for a multiplayer session:
    /// both the sim-shaping <see cref="SessionFlags"/> frozen at host startup
    /// and the live gameplay toggles / maximum shovelful that can change mid-session.
    /// Kept separate from a guest's saved preferences so joining never overwrites
    /// the guest's <c>Settings.xml</c>.
    /// </summary>
    public readonly struct HostGameplaySettings : IEquatable<HostGameplaySettings>
    {
        public const float MinShovelful = 1f;
        public const float MaxShovelful = 8f;
        public const float DefaultShovelful = 6f;

        public HostGameplaySettings(SessionFlags session, LiveSettingsFlags live, float shovelful)
        {
            Session = NormalizeSession(session);
            Live = live & LiveSettingsFlags.AllMask;
            Shovelful = NormalizeShovelful(shovelful);
        }

        public SessionFlags Session { get; }
        public LiveSettingsFlags Live { get; }
        public float Shovelful { get; }

        public bool RealisticFireboxes => (Session & SessionFlags.RealisticFireboxes) != 0;
        public bool RealisticInjectors => (Session & SessionFlags.RealisticInjectors) != 0;
        public bool InjectorSteamValves => (Session & SessionFlags.InjectorSteamValves) != 0;
        public bool FusiblePlugs => (Session & SessionFlags.FusiblePlugs) != 0;
        public bool RetrofitS282Stoker => (Session & SessionFlags.RetrofitS282Stoker) != 0;
        public bool StokerJams => (Session & SessionFlags.StokerJams) != 0;
        public bool S282FeedPump => (Session & SessionFlags.S282FeedPump) != 0;
        public bool S282Booster => (Session & SessionFlags.S282Booster) != 0;
        public bool S282OilBurner => (Session & SessionFlags.S282OilBurner) != 0;
        public bool S060OilBurner => (Session & SessionFlags.S060OilBurner) != 0;
        public bool FitBoosters => (Session & SessionFlags.FitBoosters) != 0;
        public bool FitFeedPumps => (Session & SessionFlags.FitFeedPumps) != 0;
        public bool RealisticOilBurners => (Session & SessionFlags.RealisticOilBurners) != 0;
        public bool UnlistedEngines => (Session & SessionFlags.UnlistedEngines) != 0;
        public bool HotWaterStands => (Session & SessionFlags.HotWaterStands) != 0;

        public bool RealisticCylinders => (Live & LiveSettingsFlags.RealisticCylinders) != 0;
        public bool CabooseStove => (Live & LiveSettingsFlags.CabooseStove) != 0;
        public bool StartupShovelBoost => (Live & LiveSettingsFlags.StartupShovelBoost) != 0;
        public bool PrototypeAutoFireDoor => (Live & LiveSettingsFlags.PrototypeAutoFireDoor) != 0;

        public static bool IsValidWire(ushort sessionBits, byte liveBits, float shovelful) =>
            (sessionBits & ~(ushort)SessionFlags.AllMask) == 0
            && (liveBits & ~(byte)LiveSettingsFlags.AllMask) == 0
            && !float.IsNaN(shovelful) && !float.IsInfinity(shovelful)
            && shovelful >= MinShovelful && shovelful <= MaxShovelful;

        public static SessionFlags NormalizeSession(SessionFlags flags)
        {
            flags &= SessionFlags.AllMask;
            if ((flags & SessionFlags.RealisticInjectors) == 0)
                flags &= ~(SessionFlags.InjectorSteamValves | SessionFlags.S282FeedPump);
            if ((flags & SessionFlags.RealisticOilBurners) == 0)
                flags &= ~(SessionFlags.S282OilBurner | SessionFlags.S060OilBurner);
            return flags;
        }

        public static float NormalizeShovelful(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value) && value >= MinShovelful && value <= MaxShovelful
                ? (float)Math.Round(value, 1)
                : DefaultShovelful;

        public bool SameAs(HostGameplaySettings other) =>
            Session == other.Session
            && Live == other.Live
            && Math.Abs(Shovelful - other.Shovelful) < 0.05f;

        public bool SameLiveAs(HostGameplaySettings other) =>
            Live == other.Live
            && Math.Abs(Shovelful - other.Shovelful) < 0.05f;

        /// <summary>Human-readable list of host settings that differ from <paramref name="local"/>.</summary>
        public string DescribeOverridesFrom(HostGameplaySettings local)
        {
            var diffs = new List<string>();
            CheckBool(diffs, "realistic fireboxes", local.RealisticFireboxes, RealisticFireboxes);
            CheckBool(diffs, "realistic injectors", local.RealisticInjectors, RealisticInjectors);
            CheckBool(diffs, "injector steam valves", local.InjectorSteamValves, InjectorSteamValves);
            CheckBool(diffs, "fusible plugs", local.FusiblePlugs, FusiblePlugs);
            CheckBool(diffs, "S282 stoker", local.RetrofitS282Stoker, RetrofitS282Stoker);
            CheckBool(diffs, "stoker jams", local.StokerJams, StokerJams);
            CheckBool(diffs, "S282 feed pump", local.S282FeedPump, S282FeedPump);
            CheckBool(diffs, "S282 booster", local.S282Booster, S282Booster);
            CheckBool(diffs, "S282 oil burner", local.S282OilBurner, S282OilBurner);
            CheckBool(diffs, "S060 oil burner", local.S060OilBurner, S060OilBurner);
            CheckBool(diffs, "boosters", local.FitBoosters, FitBoosters);
            CheckBool(diffs, "feed pumps", local.FitFeedPumps, FitFeedPumps);
            CheckBool(diffs, "oil burners", local.RealisticOilBurners, RealisticOilBurners);
            CheckBool(diffs, "unlisted engines", local.UnlistedEngines, UnlistedEngines);
            CheckBool(diffs, "hot water at every stand", local.HotWaterStands, HotWaterStands);
            CheckBool(diffs, "realistic cylinders", local.RealisticCylinders, RealisticCylinders);
            CheckBool(diffs, "caboose stove", local.CabooseStove, CabooseStove);
            CheckBool(diffs, "startup shovelfuls", local.StartupShovelBoost, StartupShovelBoost);
            CheckBool(diffs, "automatic fire doors", local.PrototypeAutoFireDoor, PrototypeAutoFireDoor);
            if (Math.Abs(Shovelful - local.Shovelful) >= 0.05f)
                diffs.Add($"shovelful {Shovelful.ToString("F1", CultureInfo.InvariantCulture)} kg");
            return string.Join(", ", diffs);
        }

        private static void CheckBool(List<string> diffs, string label, bool local, bool host)
        {
            if (local != host)
                diffs.Add($"{label} {(host ? "on" : "off")}");
        }

        public bool Equals(HostGameplaySettings other) => SameAs(other);

        public override bool Equals(object obj) => obj is HostGameplaySettings other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = (int)Session;
                hash = (hash * 397) ^ (int)Live;
                hash = (hash * 397) ^ (int)Math.Round(Shovelful * 10f);
                return hash;
            }
        }

        public static bool operator ==(HostGameplaySettings a, HostGameplaySettings b) => a.Equals(b);
        public static bool operator !=(HostGameplaySettings a, HostGameplaySettings b) => !a.Equals(b);
    }
}
