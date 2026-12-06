using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public sealed class SessionSettingsTests
    {
        [Fact]
        public void Normalizes_dependent_session_flags_and_shovelful_bounds()
        {
            // Dependent flags clear when their prerequisite is off.
            var noInjectors = new HostGameplaySettings(
                SessionFlags.InjectorSteamValves | SessionFlags.S282FeedPump | SessionFlags.S282OilBurner,
                LiveSettingsFlags.RealisticCylinders,
                float.NaN);
            Assert.False(noInjectors.RealisticInjectors);
            Assert.False(noInjectors.InjectorSteamValves);
            Assert.False(noInjectors.S282FeedPump);
            Assert.False(noInjectors.RealisticOilBurners);
            Assert.False(noInjectors.S282OilBurner);
            Assert.True(noInjectors.RealisticCylinders);
            Assert.Equal(HostGameplaySettings.DefaultShovelful, noInjectors.Shovelful, 3);

            // Out-of-range shovelful falls back to default; valid shovelful rounds to 0.1 kg.
            var low = new HostGameplaySettings(SessionFlags.AllMask, LiveSettingsFlags.AllMask, 0.2f);
            Assert.Equal(HostGameplaySettings.DefaultShovelful, low.Shovelful, 3);
            var ok = new HostGameplaySettings(SessionFlags.AllMask, LiveSettingsFlags.AllMask, 4.54f);
            Assert.Equal(4.5f, ok.Shovelful, 3);
            Assert.True(ok.InjectorSteamValves);
            Assert.True(ok.S282FeedPump);
            Assert.True(ok.S282OilBurner);
        }

        [Fact]
        public void Wire_validation_rejects_unknown_bits_and_bad_shovelful()
        {
            Assert.True(HostGameplaySettings.IsValidWire((ushort)SessionFlags.AllMask, (byte)LiveSettingsFlags.AllMask, 6f));
            Assert.False(HostGameplaySettings.IsValidWire((ushort)(1 << 14), 0, 6f));
            Assert.False(HostGameplaySettings.IsValidWire(0, (byte)(1 << 4), 6f));
            Assert.False(HostGameplaySettings.IsValidWire(0, 0, 0.5f));
            Assert.False(HostGameplaySettings.IsValidWire(0, 0, 9.0f));
            Assert.False(HostGameplaySettings.IsValidWire(0, 0, float.NaN));
            Assert.False(HostGameplaySettings.IsValidWire(0, 0, float.PositiveInfinity));
        }

        [Fact]
        public void Equality_and_difference_summary_track_session_and_live_changes()
        {
            var local = new HostGameplaySettings(
                SessionFlags.RealisticFireboxes | SessionFlags.RealisticInjectors,
                LiveSettingsFlags.RealisticCylinders | LiveSettingsFlags.CabooseStove | LiveSettingsFlags.PrototypeAutoFireDoor,
                6.0f);
            var host = new HostGameplaySettings(
                SessionFlags.RealisticFireboxes | SessionFlags.RealisticInjectors | SessionFlags.S282Booster,
                LiveSettingsFlags.RealisticCylinders,
                4.5f);

            Assert.NotEqual(local, host);
            Assert.False(local.SameAs(host));
            Assert.False(local.SameLiveAs(host));
            Assert.True(local.PrototypeAutoFireDoor);
            Assert.False(host.PrototypeAutoFireDoor);
            var summary = host.DescribeOverridesFrom(local);
            Assert.Contains("S282 booster on", summary);
            Assert.Contains("caboose stove off", summary);
            Assert.Contains("automatic fire doors off", summary);
            Assert.Contains("shovelful 4.5 kg", summary);
            Assert.Equal("", host.DescribeOverridesFrom(host));
        }
    }
}
