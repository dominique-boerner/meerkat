using Meerkat.App.Startup;

namespace Meerkat.Tests.App;

/// <summary>Needs the registry of Windows, so it stays apart from the tests that also run on Linux.</summary>
public sealed class RegistryAutostartTests
{
    [Fact]
    public void RegistryAutostart_AddsAndRemovesTheQuotedProgramPath()
    {
        var keyPath = $@"Software\Meerkat.Tests\{Guid.NewGuid():N}";
        var autostart = new RegistryAutostart(@"C:\Program Files\Meerkat\Meerkat.exe", keyPath, "Meerkat");
        try
        {
            Assert.False(autostart.IsEnabled);

            autostart.SetEnabled(true);
            Assert.True(autostart.IsEnabled);
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath))
            {
                Assert.Equal("\"C:\\Program Files\\Meerkat\\Meerkat.exe\"", key?.GetValue("Meerkat"));
            }

            autostart.SetEnabled(false);
            autostart.SetEnabled(false);
            Assert.False(autostart.IsEnabled);
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Meerkat.Tests", throwOnMissingSubKey: false);
        }
    }
}
