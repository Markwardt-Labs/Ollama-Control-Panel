namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of the view models.</summary>
public sealed class ViewModelTests
{
    private readonly Mock<IOllamaClient> client = new();
    private readonly Mock<IDialogService> dialogs = new();
    private readonly Mock<IConfigurationStore> store = new();
    private readonly Mock<IStatusReporter> status = new();

    private ModelsViewModel CreateModels()
    {
        client.Setup(api => api.Show(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ModelInformation());
        client.Setup(api => api.ListModels(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        return new(client.Object, dialogs.Object, new(client.Object, TimeProvider.System, status.Object), status.Object);
    }

    private SettingsViewModel CreateSettings(ServiceConfiguration configuration)
    {
        store.Setup(files => files.Read(It.IsAny<CancellationToken>())).ReturnsAsync(configuration);
        store.Setup(files => files.Render(It.IsAny<IReadOnlyList<EnvironmentVariable>>())).Returns("text");
        store.Setup(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new CommandResult { ExitCode = 0 });
        return new(store.Object, new SettingCatalog(), dialogs.Object, status.Object);
    }

    /// <summary>Nothing is deleted unless the user confirms.</summary>
    /// <param name="confirmed">The user's answer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteRequiresConfirmation(bool confirmed)
    {
        ModelsViewModel models = CreateModels();
        models.SelectedModel = new() { Name = "a:1" };
        dialogs.Setup(dialog => dialog.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(confirmed);

        await models.DeleteCommand.ExecuteAsync(null);

        client.Verify(api => api.Delete("a:1", It.IsAny<CancellationToken>()), confirmed ? Times.Once() : Times.Never());
    }

    /// <summary>A context length that is not a positive number never reaches the server.</summary>
    [Fact]
    public async Task LoadRejectsBadContextLength()
    {
        ModelsViewModel models = CreateModels();
        models.SelectedModel = new() { Name = "a:1" };
        models.ContextLength = "lots";

        await models.LoadCommand.ExecuteAsync(null);

        client.Verify(api => api.Load(It.IsAny<OllamaModel>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never());
        status.Verify(reporter => reporter.ReportError(It.IsAny<string>()));
    }

    /// <summary>Refreshing keeps the selected model.</summary>
    [Fact]
    public async Task RefreshKeepsSelection()
    {
        ModelsViewModel models = CreateModels();
        client.Setup(api => api.ListModels(It.IsAny<CancellationToken>())).ReturnsAsync([new() { Name = "b" }, new() { Name = "a" }]);
        models.SelectedModel = new() { Name = "b" };

        await models.Refresh();

        Assert.Equal(["a", "b"], models.Models.Select(model => model.Name));
        Assert.Equal("b", models.SelectedModel?.Name);
    }

    /// <summary>Loaded model rows are updated in place and removed once unloaded.</summary>
    [Fact]
    public async Task RunningRowsAreReused()
    {
        RunningViewModel running = new(client.Object, TimeProvider.System, status.Object);
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ReturnsAsync([new() { Name = "a", Size = 10 }]);
        await running.Refresh(TestContext.Current.CancellationToken);
        RunningModelViewModel row = Assert.Single(running.Models);
        await running.Refresh(TestContext.Current.CancellationToken);

        Assert.Same(row, Assert.Single(running.Models));
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));
        await running.Refresh(TestContext.Current.CancellationToken);
        Assert.True(running.IsEmpty);
    }

    /// <summary>Only filled in fields and custom variables are applied.</summary>
    [Fact]
    public async Task ApplySendsOnlyOverrides()
    {
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf", Overrides = new Dictionary<string, string> { ["OLLAMA_DEBUG"] = "true", ["CUSTOM"] = "x" } });
        await settings.Reload();
        settings.Settings.Single(setting => setting.Definition.Name == "OLLAMA_KEEP_ALIVE").Value = " 1h ";
        dialogs.Setup(dialog => dialog.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        List<EnvironmentVariable> applied = [];
        store.Setup(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), true, It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<EnvironmentVariable> overrides, bool _, CancellationToken _) => applied.AddRange(overrides))
            .ReturnsAsync(new CommandResult { ExitCode = 0 });

        await settings.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(["OLLAMA_KEEP_ALIVE=1h", "OLLAMA_DEBUG=true", "CUSTOM=x"], applied.Select(variable => $"{variable.Name}={variable.Value}"));
    }

    /// <summary>Declining the confirmation writes nothing.</summary>
    [Fact]
    public async Task ApplyRequiresConfirmation()
    {
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf" });
        await settings.Reload();

        await settings.ApplyCommand.ExecuteAsync(null);

        store.Verify(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>Apply stays disabled if the files were never read, so they cannot be erased.</summary>
    [Fact]
    public async Task ApplyIsDisabledAfterFailedRead()
    {
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf" });
        await settings.Reload();
        store.Setup(files => files.Read(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("no systemd"));

        await settings.Reload();

        Assert.False(settings.ApplyCommand.CanExecute(null));
    }

    /// <summary>The list editor cannot erase a free text value.</summary>
    [Fact]
    public void HiddenChoiceListCannotClearText()
    {
        SettingViewModel setting = new(new() { Name = "A", Title = "A", Description = "A", DefaultText = "A" }) { Value = "keep" };

        setting.SelectedChoice = null;
        setting.SelectedChoice = string.Empty;

        Assert.Equal("keep", setting.Value);
    }

    /// <summary>Service buttons follow the service state.</summary>
    [Fact]
    public async Task ServiceCommandsFollowState()
    {
        Mock<IServiceController> services = new();
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>())).ReturnsAsync(new ServiceStatus { LoadState = "loaded", ActiveState = "inactive", SubState = "dead", UnitFileState = "disabled" });
        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));
        ServiceViewModel service = new(services.Object, client.Object, new ServerAddress(null), status.Object);

        await service.Refresh(TestContext.Current.CancellationToken);

        Assert.Equal("Stopped", service.StateText);
        Assert.True(service.StartCommand.CanExecute(null));
        Assert.False(service.StopCommand.CanExecute(null));
        Assert.True(service.ToggleBootCommand.CanExecute(null));
        Assert.False(service.IsServerReachable);
    }
}
