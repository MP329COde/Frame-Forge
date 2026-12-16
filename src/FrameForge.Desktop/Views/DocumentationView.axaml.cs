using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using FrameForge.Desktop.Controls;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Views;

public partial class DocumentationView : UserControl
{
    public DocumentationView()
    {
        InitializeComponent();
        Reader.LinkActivated += (_, target) =>
        {
            if (DataContext is DocumentationScreenViewModel screen)
            {
                screen.OpenLinkCommand.Execute(target);
            }
        };
        Reader.PropertyChanged += (_, args) =>
        {
            if (args.Property == MarkdownText.MarkdownProperty)
            {
                // Après la mise en page : le texte est sous les résultats quand une recherche est affichée.
                Dispatcher.UIThread.Post(
                    () => ReaderScroll.Offset = new Vector(0, ReaderPanel.Bounds.Y), DispatcherPriority.Loaded);
            }
        };
    }
}
