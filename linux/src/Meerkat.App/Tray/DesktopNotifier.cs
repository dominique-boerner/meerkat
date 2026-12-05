using Meerkat.Platform;
using Tmds.DBus.Protocol;

namespace Meerkat.App.Tray;

/// <summary>Shows a message through the notification service of the desktop.</summary>
internal static class DesktopNotifier
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";
    private const int TimeoutMilliseconds = 5000;

    public static async Task NotifyAsync(string summary, string body)
    {
        var address = DBusAddress.Session ?? throw new InvalidOperationException("There is no D-Bus session.");
        using var connection = new DBusConnection(address);
        await connection.ConnectAsync().ConfigureAwait(false);
        await connection.CallMethodAsync(CreateMessage(connection, summary, body)).ConfigureAwait(false);
    }

    /// <summary>The body may be read as markup, and messages name things Meerkat did not choose, such as plugins.</summary>
    internal static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);

    private static MessageBuffer CreateMessage(DBusConnection connection, string summary, string body)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, Service, "Notify", "susssasa{sv}i");
        writer.WriteString("Meerkat");
        writer.WriteUInt32(0);
        writer.WriteString(LinuxApplication.Id);
        writer.WriteString(summary);
        writer.WriteString(Escape(body));
        writer.WriteArray(Array.Empty<string>());
        writer.WriteDictionary(new Dictionary<string, VariantValue>
        {
            ["desktop-entry"] = VariantValue.String(LinuxApplication.Id),
        });
        writer.WriteInt32(TimeoutMilliseconds);
        return writer.CreateMessage();
    }
}
