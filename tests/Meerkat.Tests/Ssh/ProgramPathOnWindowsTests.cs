using System.ComponentModel;
using Meerkat.Ssh;
using Meerkat.Widgets.Docker.Processes;

namespace Meerkat.Tests.Ssh;

/// <summary>
/// On Windows too, programs that are asked for by name come from the folders of PATH. Its rules are tried with
/// folders and files that are made up, so every system runs these tests; the last two ask Windows itself.
/// </summary>
[Collection(ProcessWideCollection.Name)]
public sealed class ProgramPathOnWindowsTests
{
    private const int FileNotFound = 2;

    [Fact]
    public void AProgram_IsOnlyFoundInAFullFolderOfPath()
    {
        // The ways PATH can name the current folder or one that depends on it.
        const string Relative = @".;;tools;\tools;C:tools;\\";
        string[] files = [@"C:\OpenSSH\ssh.exe", @"D:\Other\ssh.exe", @"\\server\tools\ssh.exe"];

        Assert.Equal(@"C:\OpenSSH\ssh.exe", Find("ssh.exe", $@"{Relative};C:\Empty;C:\OpenSSH;D:\Other", files));
        Assert.Equal(@"\\server\tools\ssh.exe", Find("ssh.exe", @"\\server\tools;C:\OpenSSH", files));

        // Not even where every file is there: such a folder is never looked into.
        var failure = Assert.Throws<Win32Exception>(() => ProgramPath.FindOnWindows("ssh.exe", Relative, _ => true));
        Assert.Equal(FileNotFound, failure.NativeErrorCode);
        Assert.Throws<Win32Exception>(() => ProgramPath.FindOnWindows("ssh.exe", searchPath: null, _ => true));
    }

    [Fact]
    public void ANameWithoutAnExtension_IsThatOfAnExe()
    {
        // What Windows does with a name it is left to find itself: "docker" is never a file of just that name.
        string[] files = [@"C:\Scripts\docker", @"C:\Docker\docker.exe", @"C:\OpenSSH\ssh-keygen.exe"];

        Assert.Equal(@"C:\Docker\docker.exe", Find("docker", @"C:\Scripts;C:\Docker", files));
        Assert.Equal(@"C:\OpenSSH\ssh-keygen.exe", Find("ssh-keygen.exe", @"C:\OpenSSH", files));
    }

    [Fact]
    public void AFolderOfPath_MayStandInQuotesAndEndWithABackslash()
    {
        string[] files = [@"C:\Program Files\Docker\docker.exe", @"C:\OpenSSH\ssh.exe"];

        Assert.Equal(@"C:\Program Files\Docker\docker.exe", Find("docker", "C:\\Empty;\"C:\\Program Files\\Docker\"", files));
        Assert.Equal(@"C:\OpenSSH\ssh.exe", Find("ssh.exe", @"C:\OpenSSH\", files));
    }

    [Theory]
    [InlineData(@"C:\Tools\ssh.exe")]
    [InlineData(@".\ssh.exe")]
    [InlineData("tools/ssh.exe")]
    [InlineData("C:ssh.exe")]
    public void ANameWithAFolder_StaysAsItIs(string name) =>
        Assert.Equal(name, ProgramPath.FindOnWindows(name, @"C:\OpenSSH", _ => false));

    [OnWindowsFact]
    public void TheCommandInterpreter_IsFoundInAFolderOfPath()
    {
        var found = ProgramPath.Resolve("cmd");

        Assert.True(Path.IsPathFullyQualified(found), found);
        Assert.Equal("cmd.exe", Path.GetFileName(found));
        Assert.True(File.Exists(found), found);
    }

    [OnWindowsFact]
    public async Task AProgramThatIsOnlyInTheCurrentFolder_IsNotFound()
    {
        // Never run, so it does not have to be a program.
        using var folder = new TemporaryDirectory();
        File.WriteAllText(folder.File("meerkat-test-program.exe"), string.Empty);
        var before = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(folder.Path);
        try
        {
            var failure = Assert.Throws<Win32Exception>(() => ProgramPath.Resolve("meerkat-test-program.exe"));
            Assert.Equal(FileNotFound, failure.NativeErrorCode);

            // Left to Windows, the file would be found and refused for what is in it, which is another error.
            failure = await Assert.ThrowsAsync<Win32Exception>(
                () => new SystemProcessRunner().RunAsync("meerkat-test-program", [], CancellationToken.None));
            Assert.Equal(FileNotFound, failure.NativeErrorCode);
        }
        finally
        {
            // Windows does not delete a folder that is the current one.
            Directory.SetCurrentDirectory(before);
        }
    }

    private static string Find(string fileName, string searchPath, string[] files) =>
        ProgramPath.FindOnWindows(fileName, searchPath, file => files.Contains(file, StringComparer.OrdinalIgnoreCase));
}
