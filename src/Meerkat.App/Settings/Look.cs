using System.Text.Json.Serialization;
using Avalonia.Styling;

namespace Meerkat.App.Settings;

/// <summary>Whether Meerkat is dark or light, or as the system is.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Look>))]
public enum Look
{
    /// <summary>As the system is set, and with it when that changes.</summary>
    System,
    Dark,
    Light,
}

public static class Looks
{
    /// <summary>What to ask of the application; left to it, "System" follows the system by itself.</summary>
    public static ThemeVariant Variant(Look look) => look switch
    {
        Look.Dark => ThemeVariant.Dark,
        Look.Light => ThemeVariant.Light,
        _ => ThemeVariant.Default,
    };
}
