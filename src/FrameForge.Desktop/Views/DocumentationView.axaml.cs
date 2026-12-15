using Avalonia.Controls;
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
    }
}
