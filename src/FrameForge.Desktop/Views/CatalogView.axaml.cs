using Avalonia;
using Avalonia.Controls;

namespace FrameForge.Desktop.Views;

public partial class CatalogView : UserControl
{
    /// <summary>Largeur utile sous laquelle la liste masque langage et niveau (repris dans le volet de détail).</summary>
    private const double NarrowWidth = 860;

    public CatalogView()
    {
        InitializeComponent();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < NarrowWidth);
    }
}
