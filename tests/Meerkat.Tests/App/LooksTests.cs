using Avalonia.Styling;
using Meerkat.App.Settings;

namespace Meerkat.Tests.App;

public class LooksTests
{
    [Fact]
    public void Variant_LeavesTheSystemToTheApplication_AndNamesTheOtherTwo()
    {
        Assert.Equal(ThemeVariant.Default, Looks.Variant(Look.System));
        Assert.Equal(ThemeVariant.Dark, Looks.Variant(Look.Dark));
        Assert.Equal(ThemeVariant.Light, Looks.Variant(Look.Light));
    }

    // The bar lies on the editor, which is dark for most, whatever the system is; and nothing changes for who updates.
    [Fact]
    public void ByDefault_MeerkatIsDark() => Assert.Equal(Look.Dark, new OverlaySettings().Look);
}
