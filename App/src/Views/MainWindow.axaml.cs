namespace Markwardt.OllamaControlPanel.Views;

/// <summary>The main window, whose top bar stands in for the title bar.</summary>
internal sealed partial class MainWindow : Window
{
    /// <summary>Initializes a new instance of the <see cref="MainWindow"/> class.</summary>
    public MainWindow()
        => InitializeComponent();

    private readonly double dragThreshold = 4;
    private PointerPressedEventArgs? press;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // A maximized window has no edges to drag and no outline to show.
        if (change.Property == WindowStateProperty)
        {
            bool framed = change.GetNewValue<WindowState>() == WindowState.Normal;
            ResizeGrips.IsVisible = framed;
            Frame.BorderThickness = new(framed ? 1 : 0);
        }
    }

    private void OnGripPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: WindowEdge edge } && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginResizeDrag(edge, e);
        }
    }

    private void OnTopBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        press = null;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || IsOverButton(e))
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            this.ToggleMaximized();
        }
        else
        {
            press = e;
        }
    }

    // Moving starts only once the pointer travels: some window managers (Openbox) would otherwise swallow a double click.
    private void OnTopBarPointerMoved(object? sender, PointerEventArgs e)
    {
        if (press is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Point travel = e.GetPosition(this) - press.GetPosition(this);
        if (Math.Abs(travel.X) > dragThreshold || Math.Abs(travel.Y) > dragThreshold)
        {
            BeginMoveDrag(press);
            press = null;
        }
    }

    // A press on a disabled button is reported with the bar as its source, so the position decides.
    private bool IsOverButton(PointerEventArgs e)
        => TopBar.GetVisualDescendants().OfType<Button>().Any(button => button.IsEffectivelyVisible && new Rect(button.Bounds.Size).Contains(e.GetPosition(button)));

    private void OnTopBarPointerReleased(object? sender, PointerReleasedEventArgs e)
        => press = null;
}
