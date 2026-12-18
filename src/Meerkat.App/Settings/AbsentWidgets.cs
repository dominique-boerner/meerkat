namespace Meerkat.App.Settings;

/// <summary>
/// Keeps what the user chose for widgets that are not there at the moment, such as those of a plugin
/// that could not be loaded: storing the choices for the others must not forget theirs.
/// </summary>
public static class AbsentWidgets
{
    /// <summary>
    /// The widgets to store for a switch, such as being switched off: those it is set for now, and absent
    /// ones it was set for before.
    /// </summary>
    public static List<string> KeepChosen(IEnumerable<string> stored, IReadOnlyCollection<string> present, IEnumerable<string> chosen) =>
        [.. stored.Where(id => !present.Contains(id)), .. chosen];

    /// <summary>
    /// The values to store for a choice made per widget, such as full screen: those chosen now, and those
    /// absent widgets had before.
    /// </summary>
    public static Dictionary<string, TValue> KeepChosen<TValue>(
        IReadOnlyDictionary<string, TValue> stored,
        IReadOnlyCollection<string> present,
        IEnumerable<KeyValuePair<string, TValue>> chosen) =>
        stored.Where(entry => !present.Contains(entry.Key)).Concat(chosen).ToDictionary();

    /// <summary>The order to store: that of the present widgets, with each absent one still behind the one it followed.</summary>
    public static List<string> KeepOrder(IEnumerable<string> stored, IEnumerable<string> present)
    {
        List<string> order = [.. present];
        var previous = -1;
        foreach (var id in stored)
        {
            var index = order.IndexOf(id);
            if (index < 0)
            {
                index = previous + 1;
                order.Insert(index, id);
            }

            previous = index;
        }

        return order;
    }
}
