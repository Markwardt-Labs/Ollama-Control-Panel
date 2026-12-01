namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The journal of the service.</summary>
/// <param name="services">Reads the journal.</param>
/// <param name="status">Receives messages.</param>
internal sealed partial class LogsViewModel(IServiceController services, IStatusReporter status) : ViewModelBase(status)
{
    /// <summary>The numbers of lines that can be shown.</summary>
    public IReadOnlyList<int> LineChoices { get; } = [100, 200, 500, 2000];

    /// <summary>The number of lines to show.</summary>
    [ObservableProperty]
    public partial int Lines { get; set; } = 200;

    /// <summary>Whether the journal is re-read while it is visible.</summary>
    [ObservableProperty]
    public partial bool AutoRefresh { get; set; } = true;

    /// <summary>The journal text, or why it could not be read.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Reads the journal.</summary>
    /// <returns>A task that completes when <see cref="Text"/> is up to date.</returns>
    [RelayCommand]
    public async Task Refresh()
    {
        try
        {
            Text = await services.ReadLogs(Lines);
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            Text = exception.Message;
        }
    }

    partial void OnLinesChanged(int value)
        => _ = Refresh();
}
