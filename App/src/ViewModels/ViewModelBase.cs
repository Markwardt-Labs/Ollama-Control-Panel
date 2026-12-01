namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>Shared failure handling for view models.</summary>
/// <param name="status">Receives failure messages.</param>
internal abstract class ViewModelBase(IStatusReporter status) : ObservableObject
{
    /// <summary>Receives messages for the user.</summary>
    protected IStatusReporter Status { get; } = status;

    /// <summary>Determines whether a failure is one the application can report and carry on from.</summary>
    /// <param name="exception">The failure.</param>
    /// <returns>Whether it is expected.</returns>
    protected bool IsExpected(Exception exception)
        => exception is OllamaException or HttpRequestException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException;

    /// <summary>Runs a user requested operation, reporting expected failures instead of throwing.</summary>
    /// <param name="work">The operation.</param>
    /// <returns>Whether the operation completed.</returns>
    protected async Task<bool> Guard(Func<Task> work)
    {
        try
        {
            await work();
            return true;
        }
        catch (OperationCanceledException)
        {
            Status.Report("Cancelled.");
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            Status.ReportError(exception.Message);
        }

        return false;
    }
}
