namespace Markwardt.OllamaControlPanel.Views;

/// <summary>The minimize, maximize or restore, and close buttons of a window that has no title bar of its own.</summary>
internal sealed partial class WindowControlsView : UserControl
{
    private Window? subscribed;

    /// <summary>Initializes a new instance of the <see cref="WindowControlsView"/> class.</summary>
    public WindowControlsView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => Subscribe(TopLevel.GetTopLevel(this) as Window);
        DetachedFromVisualTree += (_, _) => Subscribe(null);
    }

    private void Subscribe(Window? window)
    {
        if (subscribed is not null)
        {
            subscribed.PropertyChanged -= OnWindowPropertyChanged;
        }

        subscribed = window;
        if (window is not null)
        {
            window.PropertyChanged += OnWindowPropertyChanged;
            ShowState(window.WindowState);
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == Window.WindowStateProperty)
        {
            ShowState(change.GetNewValue<WindowState>());
        }
    }

    private void ShowState(WindowState state)
    {
        MaximizeButton.IsVisible = state != WindowState.Maximized;
        RestoreButton.IsVisible = state == WindowState.Maximized;
    }

    private void OnMinimize(object? sender, RoutedEventArgs e)
    {
        if (subscribed is not null)
        {
            subscribed.WindowState = WindowState.Minimized;
        }
    }

    private void OnMaximizeOrRestore(object? sender, RoutedEventArgs e)
        => subscribed?.ToggleMaximized();

    private void OnClose(object? sender, RoutedEventArgs e)
        => subscribed?.Close();
}
