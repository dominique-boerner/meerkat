using Meerkat.Abstractions;

namespace Meerkat.Platform.MacOS.Tests;

/// <summary>What asks macOS itself, against the real system.</summary>
public sealed class MacSystemTests
{
    [OnMacOSFact]
    public void ASecret_IsKeptInTheKeychainUntilItIsDeleted()
    {
        // A service of its own, so that nothing of Meerkat itself is touched.
        IWidgetSecretStore store = new KeychainSecretStore("Meerkat.Tests");
        var key = "test-" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.Null(store.Read(key));

            store.Write(key, "first ünïcödé secret");
            Assert.Equal("first ünïcödé secret", store.Read(key));

            store.Write(key, "second");
            Assert.Equal("second", store.Read(key));
        }
        finally
        {
            store.Delete(key);
        }

        Assert.Null(store.Read(key));

        // Deleting what is not there is no failure.
        store.Delete(key);
    }

    [OnMacOSFact]
    public void ThePowerSourceAndTheSettingForMotion_CanBeAsked()
    {
        _ = new MacPowerStatus().IsOnBattery;
        _ = new MacSystemAnimations().AreEnabled;
    }
}
