namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ServiceController"/>, <see cref="PrivilegedRunner"/> and <see cref="UnitName"/>.</summary>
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
    }

    /// <summary>State changes go through the privileged runner.</summary>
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

    /// <summary>A failing journal command is an error rather than empty logs.</summary>
    [Fact]
    public async Task ReadLogsThrowsOnFailure()
    {
        Answer(new() { ExitCode = 1, Error = "nope" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create().ReadLogs(10, TestContext.Current.CancellationToken));
    }

    /// <summary>Names that systemctl could read as options or paths are refused.</summary>
    /// <param name="name">The bad name.</param>
    [Theory]
    [InlineData("--force")]
    [InlineData("../x")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a\nb")]
    [InlineData("")]
    public void UnitNameRejectsUnsafeNames(string name)
        => Assert.Throws<InvalidOperationException>(() => UnitName.Normalize(name));

    /// <summary>Unprivileged processes elevate through pkexec and explain a dismissed prompt.</summary>
    [Fact]
    public async Task PrivilegedRunnerUsesPkexec()
    {
        Answer(new() { ExitCode = 126 });

        CommandResult result = await new PrivilegedRunner(commands.Object, false).Run("systemctl", ["stop", "x"], cancellation: TestContext.Current.CancellationToken);

        Assert.Equal("Authorization was dismissed or denied.", result.FailureText);
        commands.Verify(runner => runner.Run("pkexec", new[] { "systemctl", "stop", "x" }, null, It.IsAny<CancellationToken>()));
    }

    /// <summary>A root process runs commands directly.</summary>
    [Fact]
    public async Task PrivilegedRunnerRunsDirectlyAsRoot()
    {
        Answer(new() { ExitCode = 0 });

        await new PrivilegedRunner(commands.Object, true).Run("systemctl", ["stop", "x"], cancellation: TestContext.Current.CancellationToken);

        commands.Verify(runner => runner.Run("systemctl", new[] { "stop", "x" }, null, It.IsAny<CancellationToken>()));
    }
}
