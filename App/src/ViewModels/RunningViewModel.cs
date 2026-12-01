namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The models loaded into memory.</summary>
/// <param name="client">The Ollama API.</param>
/// <param name="time">Supplies the current time.</param>
/// <param name="status">Receives messages.</param>
internal sealed partial class RunningViewModel(IOllamaClient client, TimeProvider time, IStatusReporter status) : ViewModelBase(status)
{
    /// <summary>The loaded models.</summary>
    public ObservableCollection<RunningModelViewModel> Models { get; } = [];

    /// <summary>Whether no model is loaded.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    /// <summary>Updates the list, emptying it silently if the server cannot be asked.</summary>
    /// <param name="cancellation">Cancels the update.</param>
    /// <returns>A task that completes when the list is up to date.</returns>
    public async Task Refresh(CancellationToken cancellation = default)
    {
        IReadOnlyList<RunningModel> loaded;
        try
        {
            loaded = await client.ListRunning(cancellation);
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            loaded = [];
        }

        Show(loaded);
    }

    /// <summary>Empties the list.</summary>
    public void Clear()
        => Show([]);

    private void Show(IReadOnlyList<RunningModel> loaded)
    {
        foreach (RunningModelViewModel gone in Models.Where(row => loaded.All(model => model.Name != row.Name)).ToArray())
        {
            Models.Remove(gone);
        }

        foreach (RunningModel model in loaded)
        {
            RunningModelViewModel? row = Models.FirstOrDefault(existing => existing.Name == model.Name);
            if (row is null)
            {
                row = new(model.Name);
                Models.Add(row);
            }

            row.Update(model, time.GetUtcNow());
        }

        IsEmpty = Models.Count == 0;
    }

    [RelayCommand]
    private async Task Unload(RunningModelViewModel model)
    {
        await Guard(async () =>
        {
            await client.Unload(model.Name);
            Status.Report($"Unload of {model.Name} requested.");
        });
        await Refresh();
    }

    [RelayCommand]
    private async Task UnloadAll()
    {
        await Guard(async () =>
        {
            foreach (string name in Models.Select(model => model.Name).ToArray())
            {
                await client.Unload(name);
            }

            Status.Report("Unload of all models requested.");
        });
        await Refresh();
    }
}
