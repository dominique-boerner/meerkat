namespace Meerkat.Platform.MacOS.Tests;

public sealed class SearchPathTests
{
    [Fact]
    public void TheFoldersOfDeveloperTools_AreAddedBehindWhatIsThere()
    {
        string[] existing = ["/opt/homebrew/bin", "/usr/local/bin", "/Users/ada/.orbstack/bin", "/usr/bin", "/bin"];

        var path = MacPlatform.CompleteSearchPath("/usr/bin:/bin:/usr/sbin:/sbin", "/Users/ada", existing.Contains);

        Assert.Equal("/usr/bin:/bin:/usr/sbin:/sbin:/opt/homebrew/bin:/usr/local/bin:/Users/ada/.orbstack/bin", path);
    }

    [Fact]
    public void APathFromATerminal_StaysAsItIs()
    {
        var path = MacPlatform.CompleteSearchPath("/opt/homebrew/bin:/usr/bin:/bin", "/Users/ada", folder => folder == "/opt/homebrew/bin");

        Assert.Equal("/opt/homebrew/bin:/usr/bin:/bin", path);
    }
}
