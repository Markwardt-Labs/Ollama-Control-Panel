namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The installed models and what can be done with them.</summary>
/// <param name="client">The Ollama API.</param>
/// <param name="dialogs">Asks for confirmation.</param>
/// <param name="running">The loaded model list, refreshed after loads and unloads.</param>
/// <param name="status">Receives messages.</param>
internal sealed partial class ModelsViewModel(IOllamaClient client, IDialogService dialogs, RunningViewModel running, IStatusReporter status) : ViewModelBase(status)
{
    /// <summary>The installed models.</summary>
    public ObservableCollection<OllamaModel> Models { get; } = [];

    /// <summary>The model the actions apply to.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand), nameof(UnloadCommand), nameof(DeleteCommand), nameof(CopyCommand))]
    public partial OllamaModel? SelectedModel { get; set; }

    /// <summary>Parameters, template and Modelfile of the selected model.</summary>
    [ObservableProperty]
    public partial string Details { get; set; } = string.Empty;

    /// <summary>How long to keep a loaded model; empty uses the server default.</summary>
    [ObservableProperty]
    public partial string KeepAlive { get; set; } = string.Empty;

    /// <summary>The context length to load with; empty uses the server default.</summary>
    [ObservableProperty]
    public partial string ContextLength { get; set; } = string.Empty;

    /// <summary>The name for a copy of the selected model.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    public partial string CopyName { get; set; } = string.Empty;

    /// <summary>The name of a model to download.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PullCommand))]
    public partial string PullName { get; set; } = string.Empty;

    /// <summary>What the current download is doing.</summary>
    [ObservableProperty]
    public partial string PullStatus { get; set; } = string.Empty;

    /// <summary>The progress of the current download layer, from 0 to 100.</summary>
    [ObservableProperty]
    public partial double PullPercent { get; set; }

    private bool HasSelection => SelectedModel is not null;

    private bool CanCopy => HasSelection && !string.IsNullOrWhiteSpace(CopyName);

    private bool CanPull => !string.IsNullOrWhiteSpace(PullName);

    /// <summary>Reloads the installed models, keeping the selection.</summary>
    /// <returns>A task that completes when the list is up to date.</returns>
    [RelayCommand]
    public async Task Refresh()
        => await Guard(async () =>
        {
            IReadOnlyList<OllamaModel> installed = await client.ListModels();
            string? selected = SelectedModel?.Name;
            Models.Clear();
            foreach (OllamaModel model in installed.OrderBy(model => model.Name, StringComparer.OrdinalIgnoreCase))
            {
                Models.Add(model);
            }

            SelectedModel = Models.FirstOrDefault(model => model.Name == selected);
        });

    /// <summary>Shows the details of the selected model.</summary>
    /// <returns>A task that completes when <see cref="Details"/> is up to date.</returns>
    public async Task RefreshDetails()
    {
        OllamaModel? model = SelectedModel;
        if (model is null)
        {
            Details = string.Empty;
            return;
        }

        Details = "Loading details...";
        string details;
        try
        {
            details = (await client.Show(model.Name)).Describe();
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            details = exception.Message;
        }

        // The selection may have moved on while the server was answering.
        if (SelectedModel?.Name == model.Name)
        {
            Details = details;
        }
    }

    partial void OnSelectedModelChanged(OllamaModel? value)
        => _ = RefreshDetails();

    [RelayCommand(CanExecute = nameof(HasSelection), IncludeCancelCommand = true)]
    private async Task Load(CancellationToken cancellation = default)
    {
        OllamaModel model = SelectedModel!;
        await Guard(async () =>
        {
            int? length = null;
            if (!string.IsNullOrWhiteSpace(ContextLength))
            {
                length = int.TryParse(ContextLength.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed > 0
                    ? parsed
                    : throw new InvalidOperationException("The context length must be a positive whole number.");
            }

            Status.Report($"Loading {model.Name}. Large models can take several minutes...");
            await client.Load(model, KeepAlive, length, cancellation);
            Status.Report($"Loaded {model.Name}.");
        });
        await running.Refresh();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task Unload()
    {
        OllamaModel model = SelectedModel!;
        await Guard(async () =>
        {
            await client.Unload(model.Name);
            Status.Report($"Unload of {model.Name} requested.");
        });
        await running.Refresh();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task Delete()
    {
        OllamaModel model = SelectedModel!;
        if (!await dialogs.Confirm("Delete model", $"Delete {model.Name}? Getting it back means downloading or creating it again."))
        {
            return;
        }

        if (await Guard(() => client.Delete(model.Name)))
        {
            Status.Report($"Deleted {model.Name}.");
            await Refresh();
        }
    }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task Copy()
    {
        string source = SelectedModel!.Name;
        string destination = CopyName.Trim();
        if (Models.Any(model => model.Name == destination || model.Name == $"{destination}:latest")
            && !await dialogs.Confirm("Replace model", $"{destination} already exists. Replace it with a copy of {source}?"))
        {
            return;
        }

        if (await Guard(() => client.Copy(source, destination)))
        {
            Status.Report($"Copied {source} to {destination}.");
            CopyName = string.Empty;
            await Refresh();
        }
    }

    [RelayCommand(CanExecute = nameof(CanPull), IncludeCancelCommand = true)]
    private async Task Pull(CancellationToken cancellation = default)
    {
        string name = PullName.Trim();
        PullPercent = 0;
        PullStatus = "Starting...";
        bool completed = await Guard(async () =>
        {
            await foreach (PullProgress progress in client.Pull(name, cancellation))
            {
                PullStatus = progress.Description;
                PullPercent = progress.Percent ?? PullPercent;
            }
        });
        PullStatus = completed ? $"Downloaded {name}." : $"Download of {name} did not finish.";
        if (completed)
        {
            Status.Report(PullStatus);
            await Refresh();
        }
    }
}
