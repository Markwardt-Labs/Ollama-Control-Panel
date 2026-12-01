namespace Markwardt.OllamaControlPanel.Views;

/// <summary>A modal yes or no question whose result is whether the user confirmed.</summary>
internal sealed partial class ConfirmDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="ConfirmDialog"/> class.</summary>
    public ConfirmDialog()
    {
        InitializeComponent();
        Opened += (_, _) => CancelButton.Focus();
    }

    /// <summary>The question to show.</summary>
    public string Message
    {
        get => MessageText.Text ?? string.Empty;
        set => MessageText.Text = value;
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
        => Close(false);

    private void OnConfirm(object? sender, RoutedEventArgs e)
        => Close(true);
}
