using Avalonia;
using Avalonia.Markup.Xaml;

namespace Meerkat.Linux.Views.GitNotes.Tests;

public sealed partial class TestApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
