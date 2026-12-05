using Meerkat.App.Updates;

namespace Meerkat.Tests.App;

/// <summary>
/// What the shared tests of the settings get in place of the updater of Windows: Linux has none, so there
/// is only the view model that says no update is pending.
/// </summary>
internal sealed class UpdateTestContext : IDisposable
{
    public UpdateViewModel ViewModel { get; } = new();

    public void Dispose()
    {
    }
}
