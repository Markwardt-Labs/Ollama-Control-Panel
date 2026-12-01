namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>Receives messages about what the application is doing.</summary>
internal interface IStatusReporter
{
    /// <summary>Shows progress or success.</summary>
    /// <param name="message">The message.</param>
    void Report(string message);

    /// <summary>Shows a failure.</summary>
    /// <param name="message">The message.</param>
    void ReportError(string message);
}

/// <summary>The message bar at the bottom of the window.</summary>
internal sealed partial class StatusViewModel : ObservableObject, IStatusReporter
{
    /// <summary>The latest message.</summary>
    [ObservableProperty]
    public partial string Message { get; set; } = "Ready.";

    /// <summary>Whether the latest message is a failure.</summary>
    [ObservableProperty]
    public partial bool IsError { get; set; }

    /// <inheritdoc />
    public void Report(string message)
    {
        IsError = false;
        Message = message;
    }

    /// <inheritdoc />
    public void ReportError(string message)
    {
        IsError = true;
        Message = message;
    }
}
