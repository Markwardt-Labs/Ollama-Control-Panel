namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ServiceController"/>.</summary>
public sealed class ServiceControllerTests
{
    /// <summary>Initializes a new instance of the <see cref="ServiceControllerTests"/> class.</summary>
    public ServiceControllerTests()
        => preferences.SetupGet(store => store.Current).Returns(new Preferences());

    private readonly Mock<ICommandRunner> commands = new();
    private readonly Mock<IPrivilegedRunner> privileged = new();
    private readonly Mock<IPreferencesStore> preferences = new();

    private ServiceController Create()
        => new(commands.Object, privileged.Object, preferences.Object);

    private void Answer(CommandResult result)
        => commands
            .Setup(runner => runner.Run(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);

    /// <summary>The properties systemd prints become a status.</summary>
    [Fact]
    public async Task GetStatusParsesProperties()
    {
        Answer(new() { ExitCode = 0, Output = "LoadState=loaded\nActiveState=active\nSubState=running\nUnitFileState=enabled\nUser=ollama\nAmbientCapabilities=\nFragmentPath=/a.service\nDropInPaths=/d/1.conf /d/2.conf\n" });

        ServiceStatus status = await Create().GetStatus(TestContext.Current.CancellationToken);

        Assert.True(status is { IsInstalled: true, IsRunning: true, IsEnabled: true });
        Assert.Equal(["/d/1.conf", "/d/2.conf"], status.DropInPaths);
        Assert.Equal("ollama", status.User);
        Assert.Equal("/a.service", status.FragmentPath);
        commands.Verify(runner => runner.Run("systemctl", It.Is<IReadOnlyList<string>>(arguments => arguments[0] == "show" && arguments[1] == "ollama.service"), null, It.IsAny<CancellationToken>()));
    }

    /// <summary>A missing property leaves its field empty rather than failing.</summary>
    [Fact]
    public async Task GetStatusToleratesMissingProperties()
    {
        Answer(new() { ExitCode = 0, Output = "LoadState=not-found\nActiveState=inactive\n" });

        ServiceStatus status = await Create().GetStatus(TestContext.Current.CancellationToken);

        Assert.False(status.IsInstalled);
        Assert.Empty(status.DropInPaths);
        Assert.Equal(string.Empty, status.User);
    }

    /// <summary>A failing query is an error rather than an empty status.</summary>
    [Fact]
    public async Task GetStatusThrowsOnFailure()
    {
        Answer(new() { ExitCode = 1, Error = "no systemd" });

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Create().GetStatus(TestContext.Current.CancellationToken));

        Assert.Contains("no systemd", exception.Message);
    }

    /// <summary>State changes go through the privileged runner, naming the program by its full path.</summary>
    /// <param name="action">The change.</param>
    /// <param name="verb">The systemctl verb.</param>
    [Theory]
    [InlineData("Start", "start")]
    [InlineData("Stop", "stop")]
    [InlineData("Restart", "restart")]
    [InlineData("Enable", "enable")]
    [InlineData("Disable", "disable")]
    public async Task ExecuteRunsSystemctlAsRoot(string action, string verb)
    {
        await Create().Execute(Enum.Parse<ServiceAction>(action), TestContext.Current.CancellationToken);

        privileged.Verify(runner => runner.Run("/bin/systemctl", new[] { verb, "ollama.service" }, null, It.IsAny<CancellationToken>()));
    }

    /// <summary>A change that does not exist is refused rather than turned into some other command.</summary>
    [Fact]
    public async Task UnknownActionIsRefused()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Create().Execute((ServiceAction)99, TestContext.Current.CancellationToken));

        privileged.VerifyNoOtherCalls();
    }

    /// <summary>The configured service name is used, with the suffix added once.</summary>
    /// <param name="name">The configured name.</param>
    [Theory]
    [InlineData("other")]
    [InlineData("other.service")]
    public async Task ExecuteUsesConfiguredService(string name)
    {
        preferences.SetupGet(store => store.Current).Returns(new Preferences { ServiceName = name });

        await Create().Execute(ServiceAction.Start, TestContext.Current.CancellationToken);

        privileged.Verify(runner => runner.Run("/bin/systemctl", new[] { "start", "other.service" }, null, It.IsAny<CancellationToken>()));
    }

    /// <summary>The journal text comes back as printed, with systemd's hint ahead of it if there is one.</summary>
    [Fact]
    public async Task ReadLogsReturnsOutputAndHint()
    {
        Answer(new() { ExitCode = 0, Output = "line one\nline two\n" });
        Assert.Equal("line one\nline two\n", await Create().ReadLogs(5, TestContext.Current.CancellationToken));

        Answer(new() { ExitCode = 0, Output = "-- No entries --\n", Error = "Hint: you are not seeing messages from other users.\n" });
        string withHint = await Create().ReadLogs(5, TestContext.Current.CancellationToken);

        Assert.StartsWith("Hint: you are not seeing", withHint);
        Assert.EndsWith("-- No entries --\n", withHint);
        commands.Verify(runner => runner.Run("journalctl", It.Is<IReadOnlyList<string>>(arguments => arguments.Contains("--lines") && arguments.Contains("5")), null, It.IsAny<CancellationToken>()));
    }

    /// <summary>A failing journal command is an error rather than empty logs.</summary>
    [Fact]
    public async Task ReadLogsThrowsOnFailure()
    {
        Answer(new() { ExitCode = 1, Error = "nope" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create().ReadLogs(10, TestContext.Current.CancellationToken));
    }

    /// <summary>A service name that systemctl could read as an option is refused before anything runs.</summary>
    [Fact]
    public async Task UnsafeServiceNameIsRefused()
    {
        preferences.SetupGet(store => store.Current).Returns(new Preferences { ServiceName = "--now" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create().Execute(ServiceAction.Start, TestContext.Current.CancellationToken));

        privileged.VerifyNoOtherCalls();
    }
}
