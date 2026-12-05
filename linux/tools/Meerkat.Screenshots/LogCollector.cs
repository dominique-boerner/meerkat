using System.Text.RegularExpressions;
using Avalonia.Logging;

namespace Meerkat.Screenshots;

/// <summary>Prints what Avalonia complains about, above all bindings that do not resolve.</summary>
internal sealed partial class LogCollector : ILogSink
{
    public int Count { get; private set; }

    public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning;

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
        Write(level, area, source, messageTemplate, []);

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
        Write(level, area, source, messageTemplate, propertyValues);

    private void Write(LogEventLevel level, string area, object? source, string template, object?[] values)
    {
        if (!IsEnabled(level, area))
        {
            return;
        }

        Count++;
        // The placeholders of the template are filled in the order of the values.
        var index = 0;
        var message = Placeholder().Replace(template, match => index < values.Length ? $"{values[index++]}" : match.Value);
        Console.WriteLine($"    {level} {area} ({source?.GetType().Name}): {message}");
    }

    [GeneratedRegex(@"\{[^{}]+\}")]
    private static partial Regex Placeholder();
}
