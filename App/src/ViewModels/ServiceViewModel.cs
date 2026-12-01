namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The bar showing the state of the service and server, with the service controls.</summary>
/// <param name="services">Controls the service.</param>
/// <param name="client">Probes the server.</param>
/// <param name="address">The server address.</param>
/// <param name="status">Receives messages.</param>
internal sealed partial class ServiceViewModel(IServiceController services, IOllamaClient client, IServerAddress address, IStatusReporter status) : ViewModelBase(status)
{
    private ServiceStatus? current;

    /// <summary>A one word description of the service.</summary>
    [ObservableProperty]
    public partial string StateText { get; set; } = "Checking...";

    /// <summary>The systemd states behind <see cref="StateText"/>.</summary>
    [ObservableProperty]
    public partial string DetailText { get; set; } = string.Empty;

    /// <summary>Whether the API answers, and where.</summary>
    [ObservableProperty]
    public partial string ServerText { get; set; } = string.Empty;

    /// <summary>The label of the start-at-boot button.</summary>
    [ObservableProperty]
    public partial string BootButtonText { get; set; } = "Enable at boot";

    /// <summary>Whether the service is up.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Whether the service stopped because it failed.</summary>
    [ObservableProperty]
    public partial bool IsFailed { get; set; }

    /// <summary>Whether the API answered the latest probe.</summary>
    [ObservableProperty]
    public partial bool IsServerReachable { get; set; }

    /// <summary>Whether a service change is in progress.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(StopCommand), nameof(RestartCommand), nameof(ToggleBootCommand))]
    public partial bool IsBusy { get; set; }

    private bool CanStart => !IsBusy && current is { IsInstalled: true, IsRunning: false };

    private bool CanStop => !IsBusy && current is { IsInstalled: true, IsRunning: true };

    private bool CanRestart => !IsBusy && current is { IsInstalled: true };

    private bool CanToggleBoot => !IsBusy && current is { UnitFileState: "enabled" or "disabled" };

    /// <summary>Updates the service state and probes the server.</summary>
    /// <param name="cancellation">Cancels the update.</param>
    /// <returns>A task that completes when the properties are up to date.</returns>
    public async Task Refresh(CancellationToken cancellation = default)
    {
        await RefreshService(cancellation);
        try
        {
            string version = await client.GetVersion(cancellation);
            ServerText = $"API {version} at {address.Current}";
            IsServerReachable = true;
        }
        catch (Exception exception) when (IsExpected(exception) || exception is KeyNotFoundException)
        {
            ServerText = $"API not reachable at {address.Current}";
            IsServerReachable = false;
        }
    }

    private async Task RefreshService(CancellationToken cancellation = default)
    {
        try
        {
            current = await services.GetStatus(cancellation);
            StateText = !current.IsInstalled ? "Not installed"
                : current.SubState == "auto-restart" ? "Restarting after a failure"
                : current.ActiveState switch
                {
                    "active" => "Running",
                    "inactive" => "Stopped",
                    "failed" => "Failed",
                    "activating" => "Starting",
                    "deactivating" => "Stopping",
                    string other => other,
                };
            DetailText = current.IsInstalled ? $"{current.ActiveState} ({current.SubState}), boot: {current.UnitFileState}" : string.Empty;
            IsActive = current.ActiveState == "active";
            IsFailed = current.ActiveState == "failed" || current.SubState == "auto-restart";
            BootButtonText = current.IsEnabled ? "Disable at boot" : "Enable at boot";
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            current = null;
            StateText = "Unknown";
            DetailText = exception.Message;
            IsActive = false;
            IsFailed = true;
        }

        StartCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        RestartCommand.NotifyCanExecuteChanged();
        ToggleBootCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task Start()
        => Change(ServiceAction.Start);

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task Stop()
        => Change(ServiceAction.Stop);

    [RelayCommand(CanExecute = nameof(CanRestart))]
    private Task Restart()
        => Change(ServiceAction.Restart);

    [RelayCommand(CanExecute = nameof(CanToggleBoot))]
    private Task ToggleBoot()
        => Change(current is { IsEnabled: true } ? ServiceAction.Disable : ServiceAction.Enable);

    private async Task Change(ServiceAction action)
    {
        IsBusy = true;
        try
        {
            Status.Report($"{action} requested...");
            await Guard(async () =>
            {
                CommandResult result = await services.Execute(action);
                if (result.IsSuccess)
                {
                    Status.Report($"{action} succeeded.");
                }
                else
                {
                    Status.ReportError($"{action} failed: {result.FailureText}");
                }
            });
            await Refresh();
        }
        finally
        {
            IsBusy = false;
        }
    }
}
