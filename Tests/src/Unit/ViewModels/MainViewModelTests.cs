namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="MainViewModel"/>, which joins the sections and keeps live information current.</summary>
public sealed class MainViewModelTests
{
    private readonly Mock<IPreferencesStore> store = new();
    private readonly Mock<IServiceController> services = new();
    private readonly Mock<IOllamaClient> client = new();
    private readonly Mock<IConfigurationStore> configuration = new();
    private readonly Mock<IDialogService> dialogs = new();
    private readonly ServerAddress address = new(null);
    private readonly StatusViewModel status = new();
    private Preferences preferences = new();
    private ServiceConfiguration current = new() { ManagedPath = "/m.conf" };

    private MainViewModel Create(TimeSpan? pollInterval = null)
    {
        store.SetupGet(settings => settings.Current).Returns(() => preferences);
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>())).ReturnsAsync(new ServiceStatus { LoadState = "loaded", ActiveState = "active", SubState = "running", UnitFileState = "enabled" });
        services.Setup(controller => controller.ReadLogs(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync("log");
        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ReturnsAsync("1.0");
        client.Setup(api => api.ListModels(It.IsAny<CancellationToken>())).ReturnsAsync([new() { Name = "a" }]);
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        client.Setup(api => api.Show(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ModelInformation());
        configuration.Setup(files => files.Read(It.IsAny<CancellationToken>())).ReturnsAsync(() => current);
        configuration.Setup(files => files.Render(It.IsAny<IReadOnlyList<EnvironmentVariable>>())).Returns(string.Empty);
        RunningViewModel running = new(client.Object, TimeProvider.System, status);
        return new(
            store.Object,
            address,
            status,
            new(services.Object, client.Object, address, status),
            new(client.Object, dialogs.Object, running, status),
            running,
            new(configuration.Object, new SettingCatalog(), new SettingsValidator(new SettingCatalog()), dialogs.Object, status),
            new(services.Object, status),
            new(store.Object, status),
            pollInterval);
    }

    /// <summary>Startup loads the preferences, reads the configuration and shows the first view of the server.</summary>
    [Fact]
    public async Task InitializeShowsEverythingOnce()
    {
        preferences = new() { ServiceName = "ollama" };
        MainViewModel main = Create();

        await main.Initialize(TestContext.Current.CancellationToken);

        store.Verify(settings => settings.Load(It.IsAny<CancellationToken>()));
        Assert.Equal("ollama", main.Preferences.ServiceName);
        Assert.True(main.Service.IsServerReachable);
        Assert.Equal(["a"], main.Models.Models.Select(model => model.Name));
        Assert.Equal("/m.conf", main.Settings.ManagedPath);
    }

    /// <summary>The address comes from the user's choice, else the service, else the default.</summary>
    [Fact]
    public async Task AddressPrefersUserThenService()
    {
        current = new() { ManagedPath = "/m.conf", Overrides = new Dictionary<string, string> { ["OLLAMA_HOST"] = "0.0.0.0:11500" } };
        MainViewModel main = Create();

        await main.Initialize(TestContext.Current.CancellationToken);
        Assert.Equal("http://127.0.0.1:11500/", address.Current.AbsoluteUri);

        preferences = new() { ServerUrl = "http://box:1234" };
        await main.Initialize(TestContext.Current.CancellationToken);
        Assert.Equal("http://box:1234/", address.Current.AbsoluteUri);
    }

    /// <summary>An address that is not an address is reported, not ignored.</summary>
    [Fact]
    public async Task InvalidAddressIsReported()
    {
        preferences = new() { ServerUrl = "ftp://nope" };
        MainViewModel main = Create();

        await main.Initialize(TestContext.Current.CancellationToken);

        Assert.True(status.IsError);
        Assert.Contains("ftp://nope", status.Message);
    }

    /// <summary>Installed models are read when the server first answers and when it comes back, not on every poll.</summary>
    [Fact]
    public async Task ModelsAreReadWhenServerBecomesReachable()
    {
        MainViewModel main = Create();
        await main.Poll(TestContext.Current.CancellationToken);
        await main.Poll(TestContext.Current.CancellationToken);
        client.Verify(api => api.ListModels(It.IsAny<CancellationToken>()), Times.Once());

        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));
        await main.Poll(TestContext.Current.CancellationToken);
        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ReturnsAsync("1.0");
        await main.Poll(TestContext.Current.CancellationToken);

        client.Verify(api => api.ListModels(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    /// <summary>While the server does not answer nothing is shown as loaded.</summary>
    [Fact]
    public async Task UnreachableServerClearsLoadedModels()
    {
        MainViewModel main = Create();
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ReturnsAsync([new() { Name = "a" }]);
        await main.Poll(TestContext.Current.CancellationToken);
        Assert.False(main.Running.IsEmpty);

        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));
        await main.Poll(TestContext.Current.CancellationToken);

        Assert.True(main.Running.IsEmpty);
    }

    /// <summary>The journal is read as soon as it is shown, and afterwards only while it is on screen and set to refresh.</summary>
    [Fact]
    public async Task JournalIsReadOnlyWhileVisible()
    {
        MainViewModel main = Create();
        await main.Poll(TestContext.Current.CancellationToken);
        services.Verify(controller => controller.ReadLogs(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never());

        main.IsLogsSelected = true;
        await Task.Delay(100, TestContext.Current.CancellationToken);
        int afterOpening = services.Invocations.Count(call => call.Method.Name == nameof(IServiceController.ReadLogs));
        await main.Poll(TestContext.Current.CancellationToken);
        int afterPolling = services.Invocations.Count(call => call.Method.Name == nameof(IServiceController.ReadLogs));

        Assert.Equal(afterOpening + 1, afterPolling);

        main.Logs.AutoRefresh = false;
        await main.Poll(TestContext.Current.CancellationToken);
        Assert.Equal(afterPolling, services.Invocations.Count(call => call.Method.Name == nameof(IServiceController.ReadLogs)));
    }

    /// <summary>Work in progress, from any section, shows in the status bar.</summary>
    [Fact]
    public async Task IsWorkingFollowsWorkInProgress()
    {
        MainViewModel main = Create();
        List<string?> changed = [];
        main.PropertyChanged += (_, change) => changed.Add(change.PropertyName);
        Assert.False(main.IsWorking);

        main.Service.IsBusy = true;
        Assert.True(main.IsWorking);
        Assert.Contains(nameof(MainViewModel.IsWorking), changed);
        main.Service.IsBusy = false;
        Assert.False(main.IsWorking);

        TaskCompletionSource release = new();
        client.Setup(api => api.Load(It.IsAny<OllamaModel>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>())).Returns(release.Task);
        main.Models.SelectedModel = new() { Name = "a" };
        Task load = main.Models.LoadCommand.ExecuteAsync(null);
        Assert.True(main.IsWorking);
        release.SetResult();
        await load;
        Assert.False(main.IsWorking);
    }

    /// <summary>Saving preferences reconnects with them and reads the configuration again.</summary>
    [Fact]
    public async Task SavingPreferencesReconnects()
    {
        MainViewModel main = Create();
        await main.Initialize(TestContext.Current.CancellationToken);
        main.Preferences.ServerUrl = "http://other:99";
        main.Preferences.ServiceName = "ollama";
        store.Setup(settings => settings.Save(It.IsAny<Preferences>(), It.IsAny<CancellationToken>()))
            .Callback((Preferences saved, CancellationToken _) => preferences = saved)
            .Returns(Task.CompletedTask);

        await main.Preferences.SaveCommand.ExecuteAsync(null);

        Assert.Equal("http://other:99/", address.Current.AbsoluteUri);
        configuration.Verify(files => files.Read(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    /// <summary>Polling carries on until cancelled, and stopping it is not an error.</summary>
    [Fact]
    public async Task RunPollsUntilCancelled()
    {
        MainViewModel main = Create(TimeSpan.FromMilliseconds(10));
        using CancellationTokenSource cancellation = new();

        Task run = main.Run(cancellation.Token);
        while (services.Invocations.Count(call => call.Method.Name == nameof(IServiceController.GetStatus)) < 4)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await cancellation.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.False(status.IsError);
    }

    /// <summary>A failure nobody expected is shown, and polling carries on.</summary>
    [Fact]
    public async Task RunReportsUnexpectedFailureAndCarriesOn()
    {
        MainViewModel main = Create(TimeSpan.FromMilliseconds(10));
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>())).ThrowsAsync(new ArgumentException("boom"));
        using CancellationTokenSource cancellation = new();

        Task run = main.Run(cancellation.Token);
        while (services.Invocations.Count(call => call.Method.Name == nameof(IServiceController.GetStatus)) < 4)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.False(run.IsCompleted);
        await cancellation.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(status.IsError);
        Assert.Equal("Unexpected error: boom", status.Message);
    }
}
