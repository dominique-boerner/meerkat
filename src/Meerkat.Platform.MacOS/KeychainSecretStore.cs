using Meerkat.Abstractions;
using Meerkat.Platform.MacOS.Native;
using System.Runtime.InteropServices;
using System.Text;

namespace Meerkat.Platform.MacOS;

/// <summary>The keychain could not be used. The message never holds a secret.</summary>
public sealed class KeychainException(string message) : Exception(message);

/// <summary>
/// Keeps secrets in the login keychain of the user, as generic passwords of the service "Meerkat". They show
/// in the app Keychain Access (Schlüsselbundverwaltung) under that name, where the user can look at them or
/// remove them. A secret goes to the Security framework directly and never through another program.
/// </summary>
/// <param name="service">Keeps the entries of Meerkat apart from those of its tests.</param>
/// <param name="log">Told why a secret could not be read, which the contract has no other way to say.</param>
public sealed class KeychainSecretStore(string service = "Meerkat", Action<string>? log = null) : IWidgetSecretStore
{
    private const string Library = "/System/Library/Frameworks/Security.framework/Security";
    private const int Success = 0;
    private const int ItemNotFound = -25300;
    private const int DuplicateItem = -25299;

    private static readonly nint Handle = NativeLibrary.Load(Library);
    private static readonly nint ClassKey = CoreFoundation.Constant(Handle, "kSecClass");
    private static readonly nint GenericPassword = CoreFoundation.Constant(Handle, "kSecClassGenericPassword");
    private static readonly nint ServiceKey = CoreFoundation.Constant(Handle, "kSecAttrService");
    private static readonly nint AccountKey = CoreFoundation.Constant(Handle, "kSecAttrAccount");
    private static readonly nint LabelKey = CoreFoundation.Constant(Handle, "kSecAttrLabel");
    private static readonly nint ValueDataKey = CoreFoundation.Constant(Handle, "kSecValueData");
    private static readonly nint ReturnDataKey = CoreFoundation.Constant(Handle, "kSecReturnData");
    private static readonly nint MatchLimitKey = CoreFoundation.Constant(Handle, "kSecMatchLimit");
    private static readonly nint MatchLimitOne = CoreFoundation.Constant(Handle, "kSecMatchLimitOne");

    /// <summary>
    /// Returns null if there is none, and also if the keychain cannot be asked, as the stores of the other
    /// systems do: the widgets then say that nothing is stored, and the reason goes to the log.
    /// </summary>
    public string? Read(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        using var query = new Query(service, key);
        query.Add(ReturnDataKey, CoreFoundation.True);
        query.Add(MatchLimitKey, MatchLimitOne);
        var status = SecItemCopyMatching(query.Create(), out var data);
        try
        {
            if (status == Success && data != 0)
            {
                return Encoding.UTF8.GetString(CoreFoundation.ReadData(data));
            }

            if (status != ItemNotFound)
            {
                log?.Invoke($"Reading the secret '{key}' failed: {Describe(status)}");
            }

            return null;
        }
        finally
        {
            CoreFoundation.Release(data);
        }
    }

    public void Write(string key, string secret)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(secret);
        using var item = new Query(service, key);
        var value = item.Own(CoreFoundation.CreateData(Encoding.UTF8.GetBytes(secret)));
        item.Add(LabelKey, item.Own(CoreFoundation.CreateString($"{service}: {key}")));
        item.Add(ValueDataKey, value);
        var status = SecItemAdd(item.Create(), 0);
        if (status == DuplicateItem)
        {
            // There is one already: only its value changes, so what the user allowed for it stays.
            using var match = new Query(service, key);
            using var change = new Query();
            change.Add(ValueDataKey, value);
            status = SecItemUpdate(match.Create(), change.Create());
        }

        if (status != Success)
        {
            throw new KeychainException($"The secret could not be stored: {Describe(status)}");
        }
    }

    public void Delete(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        using var query = new Query(service, key);
        var status = SecItemDelete(query.Create());
        if (status is not (Success or ItemNotFound))
        {
            throw new KeychainException($"The secret could not be deleted: {Describe(status)}");
        }
    }

    private static string Describe(int status)
    {
        var message = SecCopyErrorMessageString(status, 0);
        try
        {
            return CoreFoundation.ReadString(message) is { Length: > 0 } text ? $"{text} ({status})" : $"error {status}";
        }
        finally
        {
            CoreFoundation.Release(message);
        }
    }

    [DllImport(Library)]
    private static extern int SecItemCopyMatching(nint query, out nint result);

    [DllImport(Library)]
    private static extern int SecItemAdd(nint attributes, nint result);

    [DllImport(Library)]
    private static extern int SecItemUpdate(nint query, nint attributesToUpdate);

    [DllImport(Library)]
    private static extern int SecItemDelete(nint query);

    [DllImport(Library)]
    private static extern nint SecCopyErrorMessageString(int status, nint reserved);

    /// <summary>The attributes of one request, and everything that was created for them.</summary>
    private sealed class Query : IDisposable
    {
        private readonly List<(nint Key, nint Value)> _pairs = [];
        private readonly List<nint> _owned = [];

        public Query()
        {
        }

        public Query(string service, string account)
        {
            Add(ClassKey, GenericPassword);
            Add(ServiceKey, Own(CoreFoundation.CreateString(service)));
            Add(AccountKey, Own(CoreFoundation.CreateString(account)));
        }

        public void Add(nint key, nint value) => _pairs.Add((key, value));

        public nint Own(nint value)
        {
            _owned.Add(value);
            return value;
        }

        public nint Create() => Own(CoreFoundation.CreateDictionary(_pairs));

        public void Dispose()
        {
            foreach (var value in _owned)
            {
                CoreFoundation.Release(value);
            }

            _owned.Clear();
        }
    }
}
