namespace Meerkat.App.Overlay;

/// <summary>
/// Tells which cards are new. Without the status bar no card is there to be seen, so the shell hands what is
/// new to the system as a notification instead.
/// </summary>
public sealed class AlertNews
{
    /// <summary>A card that is gone and back within this time, as with a flaky connection, is not news.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(15);

    // As many as the bar shows as cards; a notification has no room for more.
    private const int MaxLines = StatusBarViewModel.MaxAlertCards;

    // The cards seen, by their key, with the time each was found gone; null while it is there.
    private readonly Dictionary<string, DateTimeOffset?> _known = [];

    /// <summary>Takes the cards there are now and returns those that were not there before.</summary>
    public IReadOnlyList<AlertCardViewModel> Take(IReadOnlyList<AlertCardViewModel> cards, DateTimeOffset now)
    {
        foreach (var key in _known.Where(entry => now - entry.Value >= Quiet).Select(entry => entry.Key).ToList())
        {
            _known.Remove(key);
        }

        var news = cards.Where(card => !_known.ContainsKey(card.Key)).DistinctBy(card => card.Key).ToList();
        var present = cards.Select(card => card.Key).ToHashSet();
        foreach (var key in _known.Keys.Where(key => !present.Contains(key)).ToList())
        {
            _known[key] ??= now;
        }

        foreach (var key in present)
        {
            _known[key] = null;
        }

        return news;
    }

    /// <summary>One message for all that came at once: a single card as it reads, several by their titles.</summary>
    /// <param name="news">At least one card.</param>
    public static (string Title, string Message) Describe(IReadOnlyList<AlertCardViewModel> news)
    {
        if (news.Count == 1)
        {
            return (news[0].Title, news[0].Detail);
        }

        var lines = news.Take(MaxLines).Select(card => card.Title).ToList();
        if (news.Count > MaxLines)
        {
            lines.Add($"+{news.Count - MaxLines} more");
        }

        return ($"{news.Count} new alerts", string.Join('\n', lines));
    }
}
