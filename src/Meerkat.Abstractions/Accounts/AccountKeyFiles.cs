using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Meerkat.Abstractions.Accounts;

/// <summary>Lets the user choose the key file of an account, and reads it.</summary>
public static class AccountKeyFiles
{
    /// <summary>More than any key file holds. What is longer is cut here and refused where it is kept.</summary>
    private const int MostCharacters = 65536;

    /// <summary>
    /// Asks for a file with the dialog of the system and reads it as text. The content is what an
    /// account keeps; the file itself is not needed afterwards.
    /// </summary>
    /// <param name="anchor">Something in the window the dialog belongs to.</param>
    /// <returns>The name of the file and its content; null if the user chose none or no dialog can be shown here.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    public static async Task<(string Name, string Content)?> ChooseAsync(Visual anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose the key file", AllowMultiple = false });
        if (files.Count == 0)
        {
            return null;
        }

        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            var buffer = new char[MostCharacters];
            var read = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
            return (files[0].Name, new string(buffer, 0, read));
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new IOException(exception.Message, exception);
        }
    }
}
