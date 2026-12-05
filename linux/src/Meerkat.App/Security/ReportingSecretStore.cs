using System.ComponentModel;
using Meerkat.Abstractions;
using Meerkat.Platform.Secrets;

namespace Meerkat.App.Security;

/// <summary>
/// Reports a keyring that cannot be written with the exception the store of Windows uses, which is the one
/// the shared pages know to show to the user.
/// </summary>
public sealed class ReportingSecretStore(IWidgetSecretStore inner) : IWidgetSecretStore
{
    public string? Read(string key) => inner.Read(key);

    public void Write(string key, string secret)
    {
        try
        {
            inner.Write(key, secret);
        }
        catch (SecretStoreException exception)
        {
            throw new Win32Exception(exception.Message);
        }
    }

    public void Delete(string key)
    {
        try
        {
            inner.Delete(key);
        }
        catch (SecretStoreException exception)
        {
            throw new Win32Exception(exception.Message);
        }
    }
}
