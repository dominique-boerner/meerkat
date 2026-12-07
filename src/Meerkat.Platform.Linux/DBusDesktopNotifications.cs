using Tmds.DBus.Protocol;

namespace Meerkat.Platform.Linux;

/// <summary>Asks the notification service of the desktop, "org.freedesktop.Notifications" on the session bus.</summary>
/// <param name="appId">The desktop entry of Meerkat, from which the desktop takes name and icon.</param>
/// <param name="busAddress">Null or empty where the user has no session bus.</param>
internal sealed class DBusDesktopNotifications(string appId, string? busAddress) : IDesktopNotifications
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";

    // The desktop decides how long a message stays.
    private const int DefaultTimeout = -1;

    public bool IsSupported => !string.IsNullOrEmpty(busAddress);

    public async Task ShowAsync(string title, string message, CancellationToken cancellationToken = default)
    {
        if (!IsSupported)
        {
            throw new NotSupportedException("There is no session bus to send a notification over.");
        }

        // A connection of its own for each: messages are rare, and one kept open would have to be watched.
        using var connection = new DBusConnection(busAddress!);
        await connection.ConnectAsync().AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
        await connection.CallMethodAsync(CreateMessage(connection, title, message)).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The body may be read as markup, and what is told names things Meerkat did not choose.</summary>
    internal static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);

    private MessageBuffer CreateMessage(DBusConnection connection, string title, string message)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, Service, "Notify", "susssasa{sv}i");
        writer.WriteString("Meerkat");
        writer.WriteUInt32(0);
        writer.WriteString(appId);
        writer.WriteString(title);
        writer.WriteString(Escape(message));
        writer.WriteArray(Array.Empty<string>());
        writer.WriteDictionary(new Dictionary<string, VariantValue>
        {
            ["desktop-entry"] = VariantValue.String(appId),
        });
        writer.WriteInt32(DefaultTimeout);
        return writer.CreateMessage();
    }
}
