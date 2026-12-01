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
        return new(store.Object, new SettingCatalog(), new SettingsValidator(new SettingCatalog()), dialogs.Object, status.Object);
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

    private void Edit(SettingsViewModel settings, string name, string value)
        => settings.Settings.Single(setting => setting.Definition.Name == name).Value = value;

    /// <summary>Editing into a broken combination disables Apply and says why; fixing it enables Apply again.</summary>
    [Fact]
    public async Task ApplyIsBlockedWhileSettingsWouldNotWork()
    {
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf" });
        await settings.Reload();

        Edit(settings, "OLLAMA_KV_CACHE_TYPE", "q8_0");
        Assert.True(settings.ApplyCommand.CanExecute(null));
        Edit(settings, "OLLAMA_FLASH_ATTENTION", "0");

        Assert.False(settings.ApplyCommand.CanExecute(null));
        Assert.Contains("every model load would fail", settings.BlockingText);
        Edit(settings, "OLLAMA_FLASH_ATTENTION", "1");
        Assert.True(settings.ApplyCommand.CanExecute(null));
        Assert.Empty(settings.BlockingText);
    }

    /// <summary>Custom variables are checked as they are added, edited and removed.</summary>
    [Fact]
    public async Task CustomVariablesAreChecked()
    {
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf" });
        await settings.Reload();
        settings.AddVariableCommand.Execute(null);
        CustomVariableViewModel variable = Assert.Single(settings.CustomVariables);

        variable.Name = "OLLAMA_FLASH_ATTENTION";
        variable.Value = "off";

        Assert.False(settings.ApplyCommand.CanExecute(null));
        settings.RemoveVariableCommand.Execute(variable);
        Assert.True(settings.ApplyCommand.CanExecute(null));
    }

    /// <summary>Names the unit file cannot hold, including repeats, block Apply with the reason.</summary>
    [Fact]
    public async Task UnwritableVariablesAreExplained()
    {
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf" });
        store.Setup(files => files.Render(It.IsAny<IReadOnlyList<EnvironmentVariable>>())).Throws(new InvalidOperationException("A is set more than once."));

        await settings.Reload();

        Assert.False(settings.ApplyCommand.CanExecute(null));
        Assert.Contains("A is set more than once.", settings.BlockingText);
    }

    /// <summary>If another file changed so the edits no longer work, nothing is confirmed or written.</summary>
    [Fact]
    public async Task ApplyRechecksAgainstCurrentFiles()
    {
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf" });
        await settings.Reload();
        Edit(settings, "OLLAMA_KV_CACHE_TYPE", "q8_0");
        SourcedValue off = new() { Value = "0", Source = "/d/new.conf" };
        store.Setup(files => files.Read(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceConfiguration { ManagedPath = "/m.conf", Inherited = new Dictionary<string, SourcedValue> { ["OLLAMA_FLASH_ATTENTION"] = off } });

        await settings.ApplyCommand.ExecuteAsync(null);

        status.Verify(reporter => reporter.ReportError(It.Is<string>(message => message.Contains("new.conf"))));
        dialogs.Verify(dialog => dialog.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
        store.Verify(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never());
        Assert.Equal("q8_0", settings.Settings.Single(setting => setting.Definition.Name == "OLLAMA_KV_CACHE_TYPE").Value);
    }

    /// <summary>Problems in other files are shown and repeated in the confirmation, without blocking.</summary>
    [Fact]
    public async Task OtherFilesProblemsAreShownInConfirmation()
    {
        SourcedValue days = new() { Value = "1d", Source = "/d/limits.conf" };
        SettingsViewModel settings = CreateSettings(new() { ManagedPath = "/m.conf", Inherited = new Dictionary<string, SourcedValue> { ["OLLAMA_KEEP_ALIVE"] = days } });
        await settings.Reload();

        Assert.Contains("limits.conf", settings.ConcernText);
        Assert.True(settings.ApplyCommand.CanExecute(null));
        await settings.ApplyCommand.ExecuteAsync(null);
        dialogs.Verify(dialog => dialog.Confirm(It.IsAny<string>(), It.Is<string>(message => message.Contains("not a duration")), It.IsAny<CancellationToken>()));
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

    /// <summary>Only fields this application sets are marked as changed.</summary>
    [Fact]
    public void SettingIsModifiedWhenItHasValue()
    {
        SettingViewModel setting = new(new() { Name = "A", Title = "A", Description = "A", DefaultText = "A" });
        List<string?> changed = [];
        setting.PropertyChanged += (_, change) => changed.Add(change.PropertyName);

        Assert.False(setting.IsModified);
        setting.Value = " ";
        Assert.False(setting.IsModified);
        setting.Value = "1";

        Assert.True(setting.IsModified);
        Assert.Contains(nameof(SettingViewModel.IsModified), changed);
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
