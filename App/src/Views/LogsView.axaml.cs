namespace Markwardt.OllamaControlPanel.Views;

/// <summary>The journal view, which keeps the newest entries in sight.</summary>
internal sealed partial class LogsView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="LogsView"/> class.</summary>
    public LogsView()
    {
        InitializeComponent();
        LogText.TemplateApplied += (_, _) => ScrollToNewest();
        LogText.AttachedToVisualTree += (_, _) => ScrollToNewest();
        LogText.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.TextProperty)
            {
                ScrollToNewest();
            }
        };
    }

    // Posted at background priority so that it runs after the new text has been laid out.
    private void ScrollToNewest()
        => Dispatcher.UIThread.Post(
            () => LogText.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()?.ScrollToEnd(),
            DispatcherPriority.Background);
}
