using Meerkat.App.Security;

namespace Meerkat.Tests.App;

public sealed class CredentialManagerSecretStoreTests
{
    [Fact]
    public void CredentialManager_RoundTripsASecret()
    {
        var store = new CredentialManagerSecretStore("Meerkat.Tests:");
        var key = $"roundtrip/{Guid.NewGuid():N}";
        try
        {
            Assert.Null(store.Read(key));

            store.Write(key, "tökén-123");
            Assert.Equal("tökén-123", store.Read(key));

            store.Write(key, "replaced");
            Assert.Equal("replaced", store.Read(key));
        }
        finally
        {
            store.Delete(key);
        }

        Assert.Null(store.Read(key));
        store.Delete(key);
    }
}
