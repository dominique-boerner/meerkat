using Microsoft.Win32;

namespace Meerkat.Platform.Windows.Tests;

public sealed class RegistryAutostartTests
{
    [Fact]
    public void RegistryAutostart_AddsAndRemovesTheQuotedProgramPath()
    {
        // A key of its own, so that tests running at the same time do not remove each other's.
        var keyPath = $@"Software\Meerkat.Tests.Autostart\{Guid.NewGuid():N}";
        var autostart = new RegistryAutostart(@"C:\Program Files\Meerkat\Meerkat.exe", keyPath, "Meerkat");
        try
        {
            Assert.False(autostart.IsEnabled);

            autostart.SetEnabled(true);
            Assert.True(autostart.IsEnabled);
            using (var key = Registry.CurrentUser.OpenSubKey(keyPath))
            {
                Assert.Equal("\"C:\\Program Files\\Meerkat\\Meerkat.exe\"", key?.GetValue("Meerkat"));
            }

            autostart.SetEnabled(false);
            autostart.SetEnabled(false);
            Assert.False(autostart.IsEnabled);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Meerkat.Tests.Autostart", throwOnMissingSubKey: false);
        }
    }
}
