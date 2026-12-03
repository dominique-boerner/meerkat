using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Meerkat.Platform.Processes;

public sealed record CommandResult(int ExitCode, string Output, string Error);

/// <summary>Runs a short program and waits for it, for contracts that are not asynchronous.</summary>
public interface ICommandRunner
{
    /// <param name="input">Written to the program's standard input; the only way a secret may travel.</param>
    /// <exception cref="Win32Exception">The program could not be started.</exception>
    /// <exception cref="TimeoutException">The program did not end in time and was ended.</exception>
    CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? input, TimeSpan timeout);
}

public sealed class SystemCommandRunner : ICommandRunner
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    public CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? input, TimeSpan timeout)
    {
        var startInfo = new ProcessStartInfo(Resolve(fileName, Environment.GetEnvironmentVariable("PATH")))
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8WithoutBom,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Process '{fileName}' could not be started.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        try
        {
            process.StandardInput.Write(input);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The program ended without reading its input; its exit code and message tell why.
        }

        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"'{fileName}' did not answer in time.");
        }

        return new CommandResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    /// <summary>Looks the program up in the PATH only, as a shell does.</summary>
    internal static string Resolve(string fileName, string? searchPath)
    {
        if (fileName.Contains('/'))
        {
            return fileName;
        }

        return (searchPath ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)
            .Select(directory => Path.Combine(directory, fileName))
            .FirstOrDefault(File.Exists)
            ?? throw new Win32Exception(2, $"'{fileName}' was not found.");
    }
}
