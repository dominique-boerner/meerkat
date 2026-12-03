namespace Meerkat.App.Updates;

/// <summary>
/// Takes the place of the updater of Windows, which Linux does not have: there are no releases to look for,
/// and nothing here ever asks for one. The shared view models only want to know whether an update is pending.
/// </summary>
public sealed class UpdateViewModel
{
    public bool HasUpdate => false;
}
