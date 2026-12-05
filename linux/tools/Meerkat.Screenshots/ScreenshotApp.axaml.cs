using Avalonia;
using Avalonia.Markup.Xaml;

namespace Meerkat.Screenshots;

public sealed partial class ScreenshotApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
