namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="SettingsViewModel"/>.</summary>
public sealed class SettingsViewModelTests
{
    private readonly Mock<IConfigurationStore> store = new();
    private readonly Mock<IDialogService> dialogs = new();
    private readonly Mock<IStatusReporter> status = new();

    private SettingsViewModel Create(ServiceConfiguration? configuration = null)
    {
        store.Setup(files => files.Read(It.IsAny<CancellationToken>())).ReturnsAsync(configuration ?? new ServiceConfiguration { ManagedPath = "/m.conf" });
        store.Setup(files => files.Render(It.IsAny<IReadOnlyList<EnvironmentVariable>>())).Returns("rendered");
        store.Setup(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new CommandResult { ExitCode = 0 });
        dialogs.Setup(dialog => dialog.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return new(store.Object, new SettingCatalog(), new SettingsValidator(new SettingCatalog()), dialogs.Object, status.Object);
    }

    private void Edit(SettingsViewModel settings, string name, string value)
        => settings.Settings.Single(setting => setting.Definition.Name == name).Value = value;

    private SourcedValue From(string file, string value)
        => new() { Value = value, Source = $"/d/{file}" };

    private string Confirmation()
        => dialogs.Invocations.Single(call => call.Method.Name == nameof(IDialogService.Confirm)).Arguments[1]?.ToString() ?? string.Empty;

    /// <summary>The editors show what the files set, and the rest of the configuration is described.</summary>
    [Fact]
    public async Task ReloadShowsTheConfiguration()
    {
        SettingsViewModel settings = Create(new()
        {
            ManagedPath = "/etc/m.conf",
            Overrides = new Dictionary<string, string> { ["OLLAMA_KEEP_ALIVE"] = "1h", ["CUSTOM"] = "x" },
            Inherited = new Dictionary<string, SourcedValue> { ["PATH"] = From("ollama.service", "/usr/bin") },
            Warnings = ["one warning", "another"],
        });
        ServiceConfiguration? raised = null;
        settings.ConfigurationRead += (_, configuration) => raised = configuration;

        await settings.Reload();

        Assert.Equal("1h", settings.Settings.Single(setting => setting.Definition.Name == "OLLAMA_KEEP_ALIVE").Value);
        CustomVariableViewModel custom = Assert.Single(settings.CustomVariables);
        Assert.Equal(("CUSTOM", "x"), (custom.Name, custom.Value));
        Assert.Equal("/etc/m.conf", settings.ManagedPath);
        Assert.Equal("one warning\nanother", settings.WarningText);
        Assert.Equal("PATH=/usr/bin  (from ollama.service)", settings.OtherText);
        Assert.True(settings.CanApply);
        Assert.Equal("/etc/m.conf", raised?.ManagedPath);
    }

    /// <summary>A configuration that cannot be rewritten leaves Apply off.</summary>
    [Fact]
    public async Task ApplyIsOffWhenConfigurationCannotBeRewritten()
    {
        SettingsViewModel settings = Create(new() { ManagedPath = "/m.conf", CanApply = false });

        await settings.Reload();

        Assert.False(settings.ApplyCommand.CanExecute(null));
    }

    /// <summary>Apply stays disabled if the files could not be read, so they cannot be erased.</summary>
    [Fact]
    public async Task ApplyIsOffAfterFailedRead()
    {
        SettingsViewModel settings = Create();
        await settings.Reload();
        store.Setup(files => files.Read(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("no systemd"));

        await settings.Reload();

        Assert.False(settings.ApplyCommand.CanExecute(null));
        status.Verify(reporter => reporter.ReportError("no systemd"));
    }

    /// <summary>Only filled in fields and custom variables are applied, in a stable order.</summary>
    [Fact]
    public async Task ApplySendsOnlyOverrides()
    {
        SettingsViewModel settings = Create(new() { ManagedPath = "/m.conf", Overrides = new Dictionary<string, string> { ["OLLAMA_DEBUG"] = "true", ["CUSTOM"] = "x" } });
        await settings.Reload();
        Edit(settings, "OLLAMA_KEEP_ALIVE", " 1h ");
        List<EnvironmentVariable> applied = [];
        store.Setup(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), true, It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<EnvironmentVariable> overrides, bool _, CancellationToken _) => applied.AddRange(overrides))
            .ReturnsAsync(new CommandResult { ExitCode = 0 });

        await settings.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(["OLLAMA_KEEP_ALIVE=1h", "OLLAMA_DEBUG=true", "CUSTOM=x"], applied.Select(variable => $"{variable.Name}={variable.Value}"));
    }

    /// <summary>Success reloads what was written and says what to check next.</summary>
    /// <param name="restart">Whether the service restarts too.</param>
    /// <param name="message">The message shown.</param>
    [Theory]
    [InlineData(true, "Settings applied. Check the service state and logs to confirm it came back.")]
    [InlineData(false, "Settings saved.")]
    public async Task ApplySucceeds(bool restart, string message)
    {
        SettingsViewModel settings = Create();
        await settings.Reload();
        settings.RestartAfterApply = restart;

        await settings.ApplyCommand.ExecuteAsync(null);

        store.Verify(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), restart, It.IsAny<CancellationToken>()));
        status.Verify(reporter => reporter.Report(message));
        store.Verify(files => files.Read(It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    /// <summary>A refusal by the elevated command is reported, and nothing typed is lost.</summary>
    [Fact]
    public async Task ApplyFailureKeepsEdits()
    {
        SettingsViewModel settings = Create();
        await settings.Reload();
        Edit(settings, "OLLAMA_KEEP_ALIVE", "1h");
        store.Setup(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CommandResult { ExitCode = 126, Error = "Authorization was dismissed or denied." });

        await settings.ApplyCommand.ExecuteAsync(null);

        status.Verify(reporter => reporter.ReportError("Apply failed: Authorization was dismissed or denied."));
        Assert.Equal("1h", settings.Settings.Single(setting => setting.Definition.Name == "OLLAMA_KEEP_ALIVE").Value);
        store.Verify(files => files.Read(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    /// <summary>The confirmation shows exactly what is written, and what the restart will do.</summary>
    /// <param name="restart">Whether the service restarts too.</param>
    /// <param name="expected">What the confirmation says about the restart.</param>
    [Theory]
    [InlineData(true, "it will restart, which unloads all models")]
    [InlineData(false, "keeps its old settings until it restarts")]
    public async Task ConfirmationShowsWhatIsWritten(bool restart, string expected)
    {
        SettingsViewModel settings = Create();
        await settings.Reload();
        settings.RestartAfterApply = restart;

        await settings.ApplyCommand.ExecuteAsync(null);

        Assert.Contains("Write /m.conf:", Confirmation());
        Assert.Contains("rendered", Confirmation());
        Assert.Contains(expected, Confirmation());
    }

    /// <summary>With nothing to set the confirmation says the file will be removed.</summary>
    [Fact]
    public async Task ConfirmationSaysWhenFileIsRemoved()
    {
        SettingsViewModel settings = Create();
        store.Setup(files => files.Render(It.IsAny<IReadOnlyList<EnvironmentVariable>>())).Returns(string.Empty);
        await settings.Reload();

        await settings.ApplyCommand.ExecuteAsync(null);

        Assert.StartsWith("Remove /m.conf", Confirmation());
    }

    /// <summary>Declining the confirmation writes nothing.</summary>
    [Fact]
    public async Task ApplyRequiresConfirmation()
    {
        SettingsViewModel settings = Create();
        await settings.Reload();
        dialogs.Setup(dialog => dialog.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await settings.ApplyCommand.ExecuteAsync(null);

        store.Verify(files => files.Apply(It.IsAny<IReadOnlyList<EnvironmentVariable>>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>Editing into a broken combination disables Apply and says why; fixing it enables Apply again.</summary>
    [Fact]
    public async Task ApplyIsBlockedWhileSettingsWouldNotWork()
    {
        SettingsViewModel settings = Create();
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

    /// <summary>A value that is not a whole number is explained as it is typed.</summary>
    [Fact]
    public async Task BadNumbersAreExplained()
    {
        SettingsViewModel settings = Create();
        await settings.Reload();

        Edit(settings, "OLLAMA_NUM_PARALLEL", "two");

        Assert.False(settings.ApplyCommand.CanExecute(null));
        Assert.Contains("Parallel requests (OLLAMA_NUM_PARALLEL)", settings.BlockingText);
        Assert.Contains("whole number", settings.BlockingText);
    }

    /// <summary>Custom variables are checked as they are added, edited and removed.</summary>
    [Fact]
    public async Task CustomVariablesAreChecked()
    {
        SettingsViewModel settings = Create();
        await settings.Reload();
        settings.AddVariableCommand.Execute(null);
        CustomVariableViewModel variable = Assert.Single(settings.CustomVariables);

        variable.Name = "OLLAMA_FLASH_ATTENTION";
        variable.Value = "off";

        Assert.False(settings.ApplyCommand.CanExecute(null));
        settings.RemoveVariableCommand.Execute(variable);
        Assert.True(settings.ApplyCommand.CanExecute(null));
        Assert.Empty(settings.CustomVariables);
    }

    /// <summary>Names the unit file cannot hold, including repeats, block Apply with the reason.</summary>
    [Fact]
    public async Task UnwritableVariablesAreExplained()
    {
        SettingsViewModel settings = Create();
        store.Setup(files => files.Render(It.IsAny<IReadOnlyList<EnvironmentVariable>>())).Throws(new InvalidOperationException("A is set more than once."));

        await settings.Reload();

        Assert.False(settings.ApplyCommand.CanExecute(null));
        Assert.Contains("A is set more than once.", settings.BlockingText);
    }

    /// <summary>If another file changed so the edits no longer work, nothing is confirmed or written.</summary>
    [Fact]
    public async Task ApplyRechecksAgainstCurrentFiles()
    {
        SettingsViewModel settings = Create();
        await settings.Reload();
        Edit(settings, "OLLAMA_KV_CACHE_TYPE", "q8_0");
        store.Setup(files => files.Read(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceConfiguration { ManagedPath = "/m.conf", Inherited = new Dictionary<string, SourcedValue> { ["OLLAMA_FLASH_ATTENTION"] = From("new.conf", "0") } });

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
        SettingsViewModel settings = Create(new() { ManagedPath = "/m.conf", Inherited = new Dictionary<string, SourcedValue> { ["OLLAMA_KEEP_ALIVE"] = From("limits.conf", "1d") } });
        await settings.Reload();

        Assert.Contains("limits.conf", settings.ConcernText);
        Assert.True(settings.ApplyCommand.CanExecute(null));
        await settings.ApplyCommand.ExecuteAsync(null);

        Assert.Contains("Warning, from other unit files:", Confirmation());
        Assert.Contains("not a duration", Confirmation());
    }
}
