namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ServiceViewModel"/>.</summary>
public sealed class ServiceViewModelTests
{
    private readonly Mock<IServiceController> services = new();
    private readonly Mock<IOllamaClient> client = new();
    private readonly Mock<IStatusReporter> status = new();
    private ServiceStatus current = new() { LoadState = "loaded", ActiveState = "active", SubState = "running", UnitFileState = "enabled" };

    private ServiceViewModel Create()
    {
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>())).ReturnsAsync(() => current);
        services.Setup(controller => controller.Execute(It.IsAny<ServiceAction>(), It.IsAny<CancellationToken>())).ReturnsAsync(new CommandResult { ExitCode = 0 });
        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ReturnsAsync("1.2.3");
        return new(services.Object, client.Object, new ServerAddress(null), status.Object);
    }

    private void Service(string active, string sub = "running", string load = "loaded", string unit = "enabled")
        => current = new() { LoadState = load, ActiveState = active, SubState = sub, UnitFileState = unit };

    /// <summary>A running service with an answering server is shown as such.</summary>
    [Fact]
    public async Task ShowsRunningServiceAndServer()
    {
        ServiceViewModel service = Create();

        await service.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal("Running", service.StateText);
        Assert.Equal("active (running), boot: enabled", service.DetailText);
        Assert.Equal("API 1.2.3 at http://127.0.0.1:11434/", service.ServerText);
        Assert.True(service.IsActive && service.IsServerReachable && !service.IsFailed);
        Assert.Equal("Disable at boot", service.BootButtonText);
    }

    /// <summary>Each systemd state gets a plain word, and failures are marked.</summary>
    /// <param name="active">The active state.</param>
    /// <param name="sub">The sub state.</param>
    /// <param name="expected">The word shown.</param>
    /// <param name="failed">Whether the state counts as a failure.</param>
    [Theory]
    [InlineData("inactive", "dead", "Stopped", false)]
    [InlineData("failed", "failed", "Failed", true)]
    [InlineData("activating", "start", "Starting", false)]
    [InlineData("deactivating", "stop", "Stopping", false)]
    [InlineData("activating", "auto-restart", "Restarting after a failure", true)]
    [InlineData("reloading", "reload", "reloading", false)]
    public async Task NamesEachState(string active, string sub, string expected, bool failed)
    {
        Service(active, sub);
        ServiceViewModel service = Create();

        await service.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal(expected, service.StateText);
        Assert.Equal(failed, service.IsFailed);
    }

    /// <summary>A missing unit is reported and nothing can be started.</summary>
    [Fact]
    public async Task ReportsServiceThatIsNotInstalled()
    {
        Service("inactive", "dead", load: "not-found", unit: "");
        ServiceViewModel service = Create();

        await service.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal("Not installed", service.StateText);
        Assert.Equal(string.Empty, service.DetailText);
        Assert.False(service.StartCommand.CanExecute(null) || service.RestartCommand.CanExecute(null) || service.ToggleBootCommand.CanExecute(null));
    }

    /// <summary>If systemd cannot be asked, the state is unknown and the reason is shown.</summary>
    [Fact]
    public async Task ShowsUnknownWhenSystemdFails()
    {
        ServiceViewModel service = Create();
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("no systemd"));

        await service.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal(("Unknown", "no systemd", true), (service.StateText, service.DetailText, service.IsFailed));
        Assert.False(service.StopCommand.CanExecute(null));
    }

    /// <summary>A server that does not answer, or answers with something else, is shown as unreachable.</summary>
    /// <param name="failure">The kind of failure.</param>
    [Theory]
    [InlineData("connection")]
    [InlineData("no version")]
    public async Task ShowsUnreachableServer(string failure)
    {
        ServiceViewModel service = Create();
        Exception exception = failure == "connection" ? new HttpRequestException("refused") : new KeyNotFoundException();
        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

        await service.Refresh(TestContext.Current.CancellationToken);

        Assert.False(service.IsServerReachable);
        Assert.Equal("API not reachable at http://127.0.0.1:11434/", service.ServerText);
    }

    /// <summary>The buttons offer only what the state allows.</summary>
    [Fact]
    public async Task ButtonsFollowState()
    {
        Service("inactive", "dead", unit: "disabled");
        ServiceViewModel service = Create();
        await service.Refresh(TestContext.Current.CancellationToken);
        Assert.True(service.StartCommand.CanExecute(null) && service.RestartCommand.CanExecute(null) && service.ToggleBootCommand.CanExecute(null));
        Assert.False(service.StopCommand.CanExecute(null));
        Assert.Equal("Enable at boot", service.BootButtonText);

        Service("active");
        await service.Refresh(TestContext.Current.CancellationToken);
        Assert.True(service.StopCommand.CanExecute(null));
        Assert.False(service.StartCommand.CanExecute(null));

        Service("active", unit: "static");
        await service.Refresh(TestContext.Current.CancellationToken);
        Assert.False(service.ToggleBootCommand.CanExecute(null));
    }

    /// <summary>Each button asks for its own change and the state is read again afterwards.</summary>
    /// <param name="command">Which button.</param>
    /// <param name="active">The state before.</param>
    /// <param name="unit">The boot state before.</param>
    /// <param name="expected">The change that must be requested.</param>
    [Theory]
    [InlineData("Start", "inactive", "enabled", "Start")]
    [InlineData("Stop", "active", "enabled", "Stop")]
    [InlineData("Restart", "active", "enabled", "Restart")]
    [InlineData("ToggleBoot", "active", "enabled", "Disable")]
    [InlineData("ToggleBoot", "active", "disabled", "Enable")]
    public async Task ButtonsRequestTheirChange(string command, string active, string unit, string expected)
    {
        Service(active, unit: unit);
        ServiceViewModel service = Create();
        await service.Refresh(TestContext.Current.CancellationToken);
        IAsyncRelayCommand button = command switch
        {
            "Start" => service.StartCommand,
            "Stop" => service.StopCommand,
            "Restart" => service.RestartCommand,
            _ => service.ToggleBootCommand,
        };

        await button.ExecuteAsync(null);

        services.Verify(controller => controller.Execute(Enum.Parse<ServiceAction>(expected), It.IsAny<CancellationToken>()), Times.Once());
        services.Verify(controller => controller.GetStatus(It.IsAny<CancellationToken>()), Times.Exactly(2));
        status.Verify(reporter => reporter.Report($"{expected} succeeded."));
    }

    /// <summary>A refused change is reported with the reason.</summary>
    [Fact]
    public async Task ReportsRefusedChange()
    {
        ServiceViewModel service = Create();
        await service.Refresh(TestContext.Current.CancellationToken);
        services.Setup(controller => controller.Execute(ServiceAction.Stop, It.IsAny<CancellationToken>())).ReturnsAsync(new CommandResult { ExitCode = 126, Error = "Authorization was dismissed or denied." });

        await service.StopCommand.ExecuteAsync(null);

        status.Verify(reporter => reporter.ReportError("Stop failed: Authorization was dismissed or denied."));
    }

    /// <summary>The buttons are off while a change runs and come back after it.</summary>
    [Fact]
    public async Task ButtonsAreOffWhileChanging()
    {
        ServiceViewModel service = Create();
        await service.Refresh(TestContext.Current.CancellationToken);
        TaskCompletionSource<CommandResult> pending = new();
        services.Setup(controller => controller.Execute(ServiceAction.Stop, It.IsAny<CancellationToken>())).Returns(pending.Task);

        Task running = service.StopCommand.ExecuteAsync(null);

        Assert.True(service.IsBusy);
        Assert.False(service.RestartCommand.CanExecute(null));
        pending.SetResult(new CommandResult { ExitCode = 0 });
        await running;
        Assert.False(service.IsBusy);
        Assert.True(service.RestartCommand.CanExecute(null));
    }

    /// <summary>Even if refreshing fails in a way nobody expected, the buttons do not stay off for good.</summary>
    [Fact]
    public async Task ButtonsComeBackAfterAnUnexpectedFailure()
    {
        ServiceViewModel service = Create();
        await service.Refresh(TestContext.Current.CancellationToken);
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>())).ThrowsAsync(new ArgumentException("bug"));

        await Assert.ThrowsAsync<ArgumentException>(() => service.StopCommand.ExecuteAsync(null));

        Assert.False(service.IsBusy);
    }
}
