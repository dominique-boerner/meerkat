using Avalonia.Controls;

namespace Acme.Plugin;

public partial class StarterView : UserControl
{
    public StarterView() => InitializeComponent();

    public void Show(DateTimeOffset checkedAt) => CheckedAt.Text = checkedAt.ToString("T");
}
