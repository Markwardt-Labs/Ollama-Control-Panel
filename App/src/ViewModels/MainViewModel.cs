namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The main window: connects the sections and keeps live information current.</summary>
internal sealed partial class MainViewModel : ObservableObject
{
    /// <summary>Initializes a new instance of the <see cref="MainViewModel"/> class.</summary>
    /// <param name="store">The application preferences.</param>
    /// <param name="address">The server address.</param>
    /// <param name="status">The message bar.</param>
    /// <param name="service">The service bar.</param>
    /// <param name="models">The installed models section.</param>
    /// <param name="running">The loaded models section.</param>
    /// <param name="settings">The service settings section.</param>
    /// <param name="logs">The journal section.</param>
    /// <param name="preferences">The preferences section.</param>
    /// <param name="pollInterval">The time between updates of live information; three seconds if omitted.</param>
    public MainViewModel(IPreferencesStore store, IServerAddress address, StatusViewModel status, ServiceViewModel service, ModelsViewModel models, RunningViewModel running, SettingsViewModel settings, LogsViewModel logs, PreferencesViewModel preferences, TimeSpan? pollInterval = null)
    {
        this.store = store;
        this.address = address;
        this.pollInterval = pollInterval ?? TimeSpan.FromSeconds(3);
        Status = status;
        Service = service;
        Models = models;
        Running = running;
        Settings = settings;
        Logs = logs;
        Preferences = preferences;
        settings.ConfigurationRead += (_, configuration) =>
        {
            serviceHost = configuration.Effective("OLLAMA_HOST");
            Connect();
        };
        preferences.Saved += async (_, _) => await Reconnect();
        foreach (INotifyPropertyChanged source in new INotifyPropertyChanged[] { service, models.LoadCommand, models.PullCommand, settings.ApplyCommand })
        {
            source.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsWorking));
        }
    }

    private readonly IPreferencesStore store;
    private readonly IServerAddress address;
    private readonly TimeSpan pollInterval;
    private bool wasReachable;
    private string? serviceHost;

    /// <summary>The message bar.</summary>
    public StatusViewModel Status { get; }

    /// <summary>The service bar.</summary>
    public ServiceViewModel Service { get; }

    /// <summary>The installed models section.</summary>
    public ModelsViewModel Models { get; }

    /// <summary>The loaded models section.</summary>
    public RunningViewModel Running { get; }

    /// <summary>The service settings section.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>The journal section.</summary>
    public LogsViewModel Logs { get; }

    /// <summary>The preferences section.</summary>
    public PreferencesViewModel Preferences { get; }

    /// <summary>Whether a change that the user asked for is still in progress.</summary>
    public bool IsWorking => Service.IsBusy || Models.LoadCommand.IsRunning || Models.PullCommand.IsRunning || Settings.ApplyCommand.IsRunning;

    /// <summary>Whether the journal is on screen, which is the only time it is worth re-reading.</summary>
    [ObservableProperty]
    public partial bool IsLogsSelected { get; set; }

    /// <summary>Loads preferences and the first view of the server.</summary>
    /// <param name="cancellation">Cancels the startup.</param>
    /// <returns>A task that completes when everything has been shown once.</returns>
    public async Task Initialize(CancellationToken cancellation = default)
    {
        await store.Load(cancellation);
        Preferences.Show();
        await Reconnect(cancellation);
    }

    /// <summary>Updates live information once.</summary>
    /// <param name="cancellation">Cancels the update.</param>
    /// <returns>A task that completes when the update is shown.</returns>
    public async Task Poll(CancellationToken cancellation = default)
    {
        await Service.Refresh(cancellation);
        if (Service.IsServerReachable)
        {
            await Running.Refresh(cancellation);
            if (!wasReachable)
            {
                await Models.Refresh();
            }
        }
        else
        {
            Running.Clear();
        }

        wasReachable = Service.IsServerReachable;
        if (IsLogsSelected && Logs.AutoRefresh)
        {
            await Logs.Refresh();
        }
    }

    /// <summary>Polls repeatedly until cancelled, reporting an unexpected failure and carrying on.</summary>
    /// <param name="cancellation">Stops the polling.</param>
    /// <returns>A task that ends when cancelled.</returns>
    public async Task Run(CancellationToken cancellation = default)
    {
        try
        {
            await Report(() => Initialize(cancellation));
            using PeriodicTimer timer = new(pollInterval);
            while (await timer.WaitForNextTickAsync(cancellation))
            {
                await Report(() => Poll(cancellation));
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
    }

    partial void OnIsLogsSelectedChanged(bool value)
    {
        if (value)
        {
            _ = Logs.Refresh();
        }
    }

    private async Task Report(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Status.ReportError($"Unexpected error: {exception.Message}");
        }
    }

    private async Task Reconnect(CancellationToken cancellation = default)
    {
        wasReachable = false;
        serviceHost = null;
        Connect();
        await Settings.Reload();
        await Poll(cancellation);
    }

    private void Connect()
    {
        try
        {
            address.Resolve(store.Current.ServerUrl, serviceHost);
        }
        catch (InvalidOperationException exception)
        {
            Status.ReportError(exception.Message);
        }
    }
}
