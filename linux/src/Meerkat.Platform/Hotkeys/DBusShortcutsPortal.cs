using Tmds.DBus.Protocol;

namespace Meerkat.Platform.Hotkeys;

/// <summary>Talks to "org.freedesktop.portal.GlobalShortcuts" on the session bus.</summary>
/// <param name="appId">Under which the desktop keeps the user's choices; needs a desktop entry of that name.</param>
/// <param name="busAddress">Null uses the session bus of the user.</param>
public sealed class DBusShortcutsPortal(string appId, string? busAddress = null) : IShortcutsPortal
{
    private const string Service = "org.freedesktop.portal.Desktop";
    private const string ObjectPath = "/org/freedesktop/portal/desktop";
    private const string ShortcutsInterface = "org.freedesktop.portal.GlobalShortcuts";
    private const string RequestInterface = "org.freedesktop.portal.Request";
    private const string SessionInterface = "org.freedesktop.portal.Session";
    private const string RegistryInterface = "org.freedesktop.host.portal.Registry";

    private DBusConnection? _connection;
    private string? _session;
    private uint _version;
    private readonly List<IDisposable> _subscriptions = [];

    public event EventHandler<string>? Activated;

    public event EventHandler<IReadOnlyList<BoundShortcut>>? ShortcutsChanged;

    public async Task<uint> ConnectAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            return _version;
        }

        var address = busAddress ?? DBusAddress.Session;
        if (string.IsNullOrEmpty(address))
        {
            throw new PortalException("There is no session bus to ask for global hotkeys.");
        }

        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync().ConfigureAwait(false);
            await RegisterAsync(connection).ConfigureAwait(false);
            _version = await connection.CallMethodAsync(CreateVersionCall(connection), ReadVersion).WaitAsync(cancellationToken).ConfigureAwait(false);

            _subscriptions.Add(await connection.AddMatchAsync(
                SignalRule(ObjectPath, ShortcutsInterface, "Activated"), ReadActivated, OnActivated, emitOnCapturedContext: false).ConfigureAwait(false));
            _subscriptions.Add(await connection.AddMatchAsync(
                SignalRule(ObjectPath, ShortcutsInterface, "ShortcutsChanged"), ReadShortcutsChanged, OnShortcutsChanged, emitOnCapturedContext: false).ConfigureAwait(false));
        }
        catch (Exception exception)
        {
            _subscriptions.Clear();
            connection.Dispose();
            if (exception is OperationCanceledException)
            {
                throw;
            }

            throw new PortalException($"The desktop offers no global hotkeys to applications: {exception.Message}", exception);
        }

        _connection = connection;
        return _version;
    }

    public async Task<IReadOnlyList<BoundShortcut>> BindAsync(IReadOnlyList<PortalShortcut> shortcuts, CancellationToken cancellationToken)
    {
        var connection = _connection ?? throw new PortalException("Not connected to the portal.");
        try
        {
            await CloseSessionAsync(connection).ConfigureAwait(false);

            var sessionToken = NewToken();
            var created = await RequestAsync(connection, token => CreateSessionCall(connection, token, sessionToken), cancellationToken).ConfigureAwait(false);
            _session = created.TryGetValue("session_handle", out var handle)
                ? handle.Type == VariantValueType.ObjectPath ? handle.GetObjectPathAsString() : handle.GetString()
                : throw new PortalException("The desktop opened no session for the global hotkeys.");

            var bound = await RequestAsync(connection, token => CreateBindCall(connection, token, _session, shortcuts), cancellationToken).ConfigureAwait(false);
            return bound.TryGetValue("shortcuts", out var list) ? ReadShortcuts(list) : [];
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or PortalException))
        {
            throw new PortalException($"The global hotkeys could not be set up: {exception.Message}", exception);
        }
    }

    public async Task ConfigureAsync(CancellationToken cancellationToken)
    {
        if (_connection is not { } connection || _session is not { } session)
        {
            throw new PortalException("There are no hotkeys to configure.");
        }

        try
        {
            await connection.CallMethodAsync(CreateConfigureCall(connection, session)).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new PortalException($"The settings of the hotkeys could not be opened: {exception.Message}", exception);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not { } connection)
        {
            return;
        }

        await CloseSessionAsync(connection).ConfigureAwait(false);
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
        _connection = null;
        connection.Dispose();
    }

    private static string NewToken() => $"meerkat_{Guid.NewGuid():N}";

    private static MatchRule SignalRule(string path, string @interface, string member) => new()
    {
        Type = MessageType.Signal,
        Sender = Service,
        Path = path,
        Interface = @interface,
        Member = member,
    };

    /// <summary>
    /// Tells the portal which application asks; outside a sandbox it would otherwise have to guess. Older
    /// portals have no such call and guess, so a failure is no reason to give up.
    /// </summary>
    private async Task RegisterAsync(DBusConnection connection)
    {
        try
        {
            await connection.CallMethodAsync(CreateRegisterCall(connection, appId)).ConfigureAwait(false);
        }
        catch (DBusErrorReplyException)
        {
        }
    }

    private async Task CloseSessionAsync(DBusConnection connection)
    {
        if (_session is not { } session)
        {
            return;
        }

        _session = null;
        try
        {
            await connection.CallMethodAsync(CreateCloseCall(connection, session)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DBusExceptionBase)
        {
            // The session is gone already, for example because the portal was restarted.
        }
    }

    /// <summary>
    /// Calls a method of the portal and waits for the answer, which arrives as a signal of a "request" object.
    /// Its path follows from the token, so it can be listened to before the call and nothing is missed.
    /// </summary>
    private static async Task<Dictionary<string, VariantValue>> RequestAsync(
        DBusConnection connection,
        Func<string, MessageBuffer> createCall,
        CancellationToken cancellationToken)
    {
        var token = NewToken();
        var sender = (connection.UniqueName ?? string.Empty).TrimStart(':').Replace('.', '_');
        var response = new TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var subscription = await connection.AddMatchAsync(
            SignalRule($"{ObjectPath}/request/{sender}/{token}", RequestInterface, "Response"),
            ReadResponse,
            (Notification<(uint, Dictionary<string, VariantValue>)> notification) =>
            {
                if (notification.HasValue)
                {
                    response.TrySetResult(notification.Value);
                }
                else if (notification.Exception is { } failure)
                {
                    response.TrySetException(failure);
                }
            },
            emitOnCapturedContext: false,
            flags: ObserverFlags.EmitOnConnectionClosed).ConfigureAwait(false);

        await connection.CallMethodAsync(createCall(token)).ConfigureAwait(false);
        var (code, results) = await response.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return code == 0
            ? results
            : throw new PortalException(code == 1 ? "The request for global hotkeys was cancelled." : "The desktop refused the request for global hotkeys.");
    }

    private static MessageBuffer CreateRegisterCall(DBusConnection connection, string appId)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, RegistryInterface, "Register", "sa{sv}");
        writer.WriteString(appId);
        writer.WriteDictionary(new Dictionary<string, VariantValue>());
        return writer.CreateMessage();
    }

    private static MessageBuffer CreateVersionCall(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, "org.freedesktop.DBus.Properties", "Get", "ss");
        writer.WriteString(ShortcutsInterface);
        writer.WriteString("version");
        return writer.CreateMessage();
    }

    private static MessageBuffer CreateSessionCall(DBusConnection connection, string handleToken, string sessionToken)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, ShortcutsInterface, "CreateSession", "a{sv}");
        writer.WriteDictionary(new Dictionary<string, VariantValue>
        {
            ["handle_token"] = VariantValue.String(handleToken),
            ["session_handle_token"] = VariantValue.String(sessionToken),
        });
        return writer.CreateMessage();
    }

    private static MessageBuffer CreateBindCall(DBusConnection connection, string handleToken, string session, IReadOnlyList<PortalShortcut> shortcuts)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, ShortcutsInterface, "BindShortcuts", "oa(sa{sv})sa{sv}");
        writer.WriteObjectPath(session);

        var array = writer.WriteArrayStart(DBusType.Struct);
        foreach (var shortcut in shortcuts)
        {
            var options = new Dictionary<string, VariantValue> { ["description"] = VariantValue.String(shortcut.Description) };
            if (shortcut.PreferredTrigger is { } trigger)
            {
                options["preferred_trigger"] = VariantValue.String(trigger);
            }

            writer.WriteStructureStart();
            writer.WriteString(shortcut.Id);
            writer.WriteDictionary(options);
        }

        writer.WriteArrayEnd(array);

        // No parent window: the application has none of the kind the portal could attach a question to.
        writer.WriteString(string.Empty);
        writer.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = VariantValue.String(handleToken) });
        return writer.CreateMessage();
    }

    private static MessageBuffer CreateConfigureCall(DBusConnection connection, string session)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPath, ShortcutsInterface, "ConfigureShortcuts", "osa{sv}");
        writer.WriteObjectPath(session);
        writer.WriteString(string.Empty);
        writer.WriteDictionary(new Dictionary<string, VariantValue>());
        return writer.CreateMessage();
    }

    private static MessageBuffer CreateCloseCall(DBusConnection connection, string session)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, session, SessionInterface, "Close");
        return writer.CreateMessage();
    }

    private static uint ReadVersion(Message message, object? state)
    {
        var reader = message.GetBodyReader();
        return reader.ReadVariantValue().GetUInt32();
    }

    private static (uint Code, Dictionary<string, VariantValue> Results) ReadResponse(Message message, object? state)
    {
        var reader = message.GetBodyReader();
        var code = reader.ReadUInt32();
        return (code, reader.ReadDictionaryOfStringToVariantValue());
    }

    private static (string Session, string Id) ReadActivated(Message message, object? state)
    {
        var reader = message.GetBodyReader();
        var session = reader.ReadObjectPathAsString();
        return (session, reader.ReadString());
    }

    private static (string Session, IReadOnlyList<BoundShortcut> Shortcuts) ReadShortcutsChanged(Message message, object? state)
    {
        var reader = message.GetBodyReader();
        var session = reader.ReadObjectPathAsString();
        var shortcuts = new List<BoundShortcut>();
        var array = reader.ReadArrayStart(DBusType.Struct);
        while (reader.HasNext(array))
        {
            reader.AlignStruct();
            var id = reader.ReadString();
            var options = reader.ReadDictionaryOfStringToVariantValue();
            shortcuts.Add(new BoundShortcut(id, TriggerText(options)));
        }

        return (session, shortcuts);
    }

    private static List<BoundShortcut> ReadShortcuts(VariantValue list)
    {
        var shortcuts = new List<BoundShortcut>();
        for (var index = 0; index < list.Count; index++)
        {
            var entry = list.GetItem(index);
            shortcuts.Add(new BoundShortcut(entry.GetItem(0).GetString(), TriggerText(entry.GetItem(1).GetDictionary<string, VariantValue>())));
        }

        return shortcuts;
    }

    private static string TriggerText(Dictionary<string, VariantValue> options) =>
        options.TryGetValue("trigger_description", out var text) ? text.GetString() : string.Empty;

    private void OnActivated(Notification<(string Session, string Id)> notification)
    {
        // The signal goes to every application with a session; only our own counts.
        if (notification.HasValue && notification.Value.Session == _session)
        {
            Activated?.Invoke(this, notification.Value.Id);
        }
    }

    private void OnShortcutsChanged(Notification<(string Session, IReadOnlyList<BoundShortcut> Shortcuts)> notification)
    {
        if (notification.HasValue && notification.Value.Session == _session)
        {
            ShortcutsChanged?.Invoke(this, notification.Value.Shortcuts);
        }
    }
}
