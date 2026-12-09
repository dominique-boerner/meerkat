using Avalonia.Controls;
using Avalonia.Data.Converters;
using Meerkat.Ssh;

namespace Meerkat.App.SettingsUi;

public partial class MachinesView : UserControl
{
    /// <summary>
    /// What the row of a machine shows below its name: the page, and with it the form, for the machine
    /// that is edited, and nothing for every other. Takes the machine, the Id of the edited one and the page.
    /// </summary>
    public static readonly IMultiValueConverter FormOfRow = new FuncMultiValueConverter<object?, object?>(
        values => values.ToList() is [SshMachine machine, string edited, MachinesPageViewModel page] && machine.Id == edited ? page : null);

    /// <summary>False for the machine that is edited, whose row offers no way to edit it once more.</summary>
    public static readonly IMultiValueConverter IsNotEdited = new FuncMultiValueConverter<object?, bool>(
        values => values.ToList() is not [SshMachine machine, string edited] || machine.Id != edited);

    public MachinesView() => InitializeComponent();

    // Picking the public half is an easy mistake; the private key has the same name without ".pub".
    internal static string PrivateKeyOf(string selected) =>
        selected.EndsWith(".pub", StringComparison.OrdinalIgnoreCase) && File.Exists(selected[..^4])
            ? selected[..^4]
            : selected;
}
